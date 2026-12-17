using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FortranToCSharp
{
    internal sealed class CompileCheckResult
    {
        public bool Executed { get; set; }
        public bool Succeeded { get; set; }
        public string ToolUsed { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public string ReportPath { get; set; }
        public string SummaryMessage { get; set; }
    }

    internal static class ProjectBuildService
    {
        private static readonly Regex CompilerDiagnosticRegex =
            new Regex(@"^(?<file>.+?)\((?<line>\d+),(?<col>\d+)\):\s*(?<sev>error|warning)\s+(?<code>[A-Za-z]+\d+):\s*(?<msg>.+?)(?:\s+\[[^\]]+\])?$",
                RegexOptions.IgnoreCase);

        public static string GenerateNet48Csproj(string outputDir, string projectName)
        {
            string safeName = SanitizeProjectName(projectName);
            string csprojPath = Path.Combine(outputDir, safeName + ".csproj");

            string xml =
                "<Project Sdk=\"Microsoft.NET.Sdk\">\r\n" +
                "  <PropertyGroup>\r\n" +
                "    <TargetFramework>net48</TargetFramework>\r\n" +
                "    <OutputType>Library</OutputType>\r\n" +
                "    <LangVersion>7.3</LangVersion>\r\n" +
                "    <RootNamespace>ConvertedFortran</RootNamespace>\r\n" +
                "    <AssemblyName>" + safeName + "</AssemblyName>\r\n" +
                "    <Deterministic>true</Deterministic>\r\n" +
                "  </PropertyGroup>\r\n" +
                "</Project>\r\n";

            File.WriteAllText(csprojPath, xml, Encoding.UTF8);
            return csprojPath;
        }

        public static CompileCheckResult RunCompileCheck(string csprojPath, Action<string> logLine)
        {
            string outputDir = Path.GetDirectoryName(csprojPath);
            string reportPath = Path.Combine(outputDir, "CompileReport.txt");

            string toolExe;
            string toolArgs;
            string toolLabel;

            if (TryResolveBuildTool(csprojPath, out toolExe, out toolArgs, out toolLabel))
            {
                if (logLine != null) logLine("Running compile check via " + toolLabel + "...");

                var rawLines = new List<string>();
                int exitCode = ExecuteBuildProcess(toolExe, toolArgs, outputDir, rawLines);

                var errors = new List<string>();
                var warnings = new List<string>();
                var errorCodeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var errorFileCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var seenErrors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seenWarnings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (string raw in rawLines)
                {
                    string line = (raw ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(line)) continue;

                    Match m = CompilerDiagnosticRegex.Match(line);
                    if (!m.Success) continue;

                    string sev = m.Groups["sev"].Value.ToLowerInvariant();
                    string code = m.Groups["code"].Value.ToUpperInvariant();
                    string file = Path.GetFileName(m.Groups["file"].Value.Trim());
                    string formatted = file + "(" + m.Groups["line"].Value + "," + m.Groups["col"].Value + "): " + code + " - " + m.Groups["msg"].Value.Trim();

                    if (sev == "error")
                    {
                        if (!seenErrors.Add(formatted)) continue;
                        errors.Add(formatted);
                        errorCodeCounts[code] = errorCodeCounts.TryGetValue(code, out int count) ? count + 1 : 1;
                        errorFileCounts[file] = errorFileCounts.TryGetValue(file, out count) ? count + 1 : 1;
                    }
                    else
                    {
                        if (!seenWarnings.Add(formatted)) continue;
                        warnings.Add(formatted);
                    }
                }

                bool succeeded = exitCode == 0 && errors.Count == 0;
                WriteCompileReport(reportPath, csprojPath, toolLabel, exitCode, succeeded, errors, warnings, errorCodeCounts, errorFileCounts, rawLines);

                if (logLine != null)
                {
                    if (succeeded)
                    {
                        logLine("  [BUILD OK] Compiled cleanly with 0 error(s), " + warnings.Count + " warning(s).");
                    }
                    else
                    {
                        logLine("  [BUILD FAILED] " + errors.Count + " error(s), " + warnings.Count + " warning(s).");

                        if (errorCodeCounts.Count > 0)
                        {
                            logLine("  Error breakdown by code:");
                            foreach (var kvp in errorCodeCounts.OrderByDescending(k => k.Value).Take(10))
                            {
                                logLine("    " + kvp.Key + ": " + kvp.Value);
                            }
                        }

                        if (errorFileCounts.Count > 0)
                        {
                            logLine("  Top files with errors:");
                            foreach (var kvp in errorFileCounts.OrderByDescending(k => k.Value).Take(10))
                            {
                                logLine("    " + kvp.Key + ": " + kvp.Value + " error(s)");
                            }
                        }

                        int previewCount = Math.Min(errors.Count, 25);
                        if (previewCount > 0)
                        {
                            logLine("  First " + previewCount + " error(s):");
                            for (int i = 0; i < previewCount; i++)
                            {
                                logLine("    " + errors[i]);
                            }
                        }
                        else if (rawLines.Count > 0)
                        {
                            logLine("  Build tool output:");
                            foreach (string l in rawLines.Where(x => !string.IsNullOrWhiteSpace(x)).Take(15))
                            {
                                logLine("    " + l.Trim());
                            }
                        }
                    }

                    logLine("  Full compile report saved to: " + reportPath);
                }

                return new CompileCheckResult
                {
                    Executed = true,
                    Succeeded = succeeded,
                    ToolUsed = toolLabel,
                    ErrorCount = errors.Count,
                    WarningCount = warnings.Count,
                    ReportPath = reportPath,
                    SummaryMessage = succeeded
                        ? "Build succeeded (0 errors, " + warnings.Count + " warnings)."
                        : "Build failed (" + errors.Count + " errors, " + warnings.Count + " warnings)."
                };
            }

            string notFoundMsg = "Compile check skipped: neither 'dotnet' nor Visual Studio 'MSBuild.exe' was found on this machine.";
            if (logLine != null) logLine("  [SKIP] " + notFoundMsg);

            return new CompileCheckResult
            {
                Executed = false,
                Succeeded = false,
                SummaryMessage = notFoundMsg
            };
        }

        private static bool TryResolveBuildTool(string csprojPath, out string exePath, out string arguments, out string label)
        {
            // 1. Prefer dotnet CLI (works seamlessly with Microsoft.NET.Sdk + net48)
            string dotnetPath = FindOnPath("dotnet.exe");
            if (!string.IsNullOrEmpty(dotnetPath))
            {
                exePath = dotnetPath;
                arguments = "build \"" + csprojPath + "\" --nologo -v minimal /p:UseSharedCompilation=false";
                label = "dotnet build";
                return true;
            }

            // 2. Fallback to Visual Studio MSBuild.exe located via vswhere.exe
            string msbuildPath = FindMsBuildViaVsWhere();
            if (!string.IsNullOrEmpty(msbuildPath))
            {
                exePath = msbuildPath;
                arguments = "\"" + csprojPath + "\" /nologo /v:minimal /t:Restore;Rebuild";
                label = "MSBuild.exe";
                return true;
            }

            exePath = null;
            arguments = null;
            label = null;
            return false;
        }

        private static string FindOnPath(string fileName)
        {
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string dir in pathEnv.Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string candidate = Path.Combine(dir.Trim(), fileName);
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }
            return null;
        }

        private static string FindMsBuildViaVsWhere()
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string vswhere = Path.Combine(pf86, "Microsoft Visual Studio", "Installer", "vswhere.exe");
            if (!File.Exists(vswhere)) return null;

            try
            {
                var lines = new List<string>();
                int code = ExecuteBuildProcess(
                    vswhere,
                    "-latest -requires Microsoft.Component.MSBuild -find MSBuild\\**\\Bin\\MSBuild.exe",
                    pf86,
                    lines);

                if (code == 0)
                {
                    string first = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l) && File.Exists(l.Trim()));
                    if (!string.IsNullOrEmpty(first)) return first.Trim();
                }
            }
            catch { }

            return null;
        }

        private static int ExecuteBuildProcess(string exePath, string arguments, string workingDir, List<string> outputLines)
        {
            var sync = new object();
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments,
                WorkingDirectory = workingDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using (var proc = new Process { StartInfo = psi })
            {
                proc.OutputDataReceived += (s, e) =>
                {
                    if (e.Data != null) { lock (sync) outputLines.Add(e.Data); }
                };
                proc.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data != null) { lock (sync) outputLines.Add(e.Data); }
                };

                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                proc.WaitForExit();
                return proc.ExitCode;
            }
        }

        private static void WriteCompileReport(
            string reportPath,
            string csprojPath,
            string toolLabel,
            int exitCode,
            bool succeeded,
            List<string> errors,
            List<string> warnings,
            Dictionary<string, int> errorCodeCounts,
            Dictionary<string, int> errorFileCounts,
            List<string> rawLines)
        {
            var sb = new StringBuilder();
            sb.AppendLine("FortranToCSharp Automated Compile Check Report");
            sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Project:   " + csprojPath);
            sb.AppendLine("Tool:      " + toolLabel);
            sb.AppendLine("Status:    " + (succeeded ? "SUCCEEDED" : "FAILED") + " (Exit Code: " + exitCode + ")");
            sb.AppendLine("Errors:    " + errors.Count);
            sb.AppendLine("Warnings:  " + warnings.Count);
            sb.AppendLine(new string('=', 72));
            sb.AppendLine();

            if (errorCodeCounts.Count > 0)
            {
                sb.AppendLine("ERRORS BY COMPILER CODE");
                sb.AppendLine(new string('-', 72));
                foreach (var kvp in errorCodeCounts.OrderByDescending(k => k.Value))
                    sb.AppendLine("  " + kvp.Key.PadRight(10) + " : " + kvp.Value);
                sb.AppendLine();
            }

            if (errorFileCounts.Count > 0)
            {
                sb.AppendLine("ERRORS BY FILE");
                sb.AppendLine(new string('-', 72));
                foreach (var kvp in errorFileCounts.OrderByDescending(k => k.Value))
                    sb.AppendLine("  " + kvp.Key.PadRight(40) + " : " + kvp.Value);
                sb.AppendLine();
            }

            if (errors.Count > 0)
            {
                sb.AppendLine("ALL ERRORS");
                sb.AppendLine(new string('-', 72));
                foreach (string err in errors) sb.AppendLine(err);
                sb.AppendLine();
            }

            if (warnings.Count > 0)
            {
                sb.AppendLine("ALL WARNINGS");
                sb.AppendLine(new string('-', 72));
                foreach (string warn in warnings) sb.AppendLine(warn);
                sb.AppendLine();
            }

            sb.AppendLine("RAW BUILD OUTPUT");
            sb.AppendLine(new string('-', 72));
            foreach (string line in rawLines) sb.AppendLine(line);

            File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);
        }

        private static string SanitizeProjectName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "ConvertedFortran";
            var chars = name.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray();
            string cleaned = new string(chars).Trim('_');
            if (string.IsNullOrEmpty(cleaned)) return "ConvertedFortran";
            return char.IsDigit(cleaned[0]) ? "_" + cleaned : cleaned;
        }
    }
}