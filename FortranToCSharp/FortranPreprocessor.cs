using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FortranToCSharp
{
    internal static class FortranPreprocessor
    {
        private static readonly Regex IncludeRegex = new Regex(@"^INCLUDE\s+(['""])([^'""]+)\1$", RegexOptions.IgnoreCase);
        private static readonly Regex PreprocDirectiveRegex = new Regex(@"^\s*#\s*(\w+)(?:\s+(.*))?$");
        private static readonly Regex DecDirectiveRegex = new Regex(@"^\s*!\s*DEC\$\s*(DEFINE|UNDEF|IF|ELSEIF|ELSE|END\s*IF)\b(?:\s+(.*))?$", RegexOptions.IgnoreCase);

        private sealed class CondFrame
        {
            public bool ParentActive { get; set; }
            public bool AnyBranchTaken { get; set; }
            public bool CurrentActive { get; set; }
        }

        public static List<string> Preprocess(string code, bool isFixedForm, string sourceFilePath = null, IEnumerable<string> externalDefines = null, Func<string, string, string> includeResolver = null)
        {
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(sourceFilePath))
            {
                try { visited.Add(Path.GetFullPath(sourceFilePath)); }
                catch { visited.Add(sourceFilePath); }
            }
            return PreprocessInternal(code ?? string.Empty, isFixedForm, sourceFilePath, visited, externalDefines, includeResolver);
        }

        private static List<string> PreprocessInternal(
            string code,
            bool isFixedForm,
            string sourceFilePath,
            HashSet<string> includeVisited,
            IEnumerable<string> externalDefines,
            Func<string, string, string> includeResolver = null)
        {
            if (!string.IsNullOrEmpty(code) && code.IndexOf('\0') >= 0)
                code = code.Replace("\0", string.Empty);
            string[] rawLines = FilterPreprocessorLines(code.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None), externalDefines);
            List<string> logicalLines = isFixedForm
                ? AssembleFixedForm(rawLines)
                : AssembleFreeForm(rawLines);

            var result = new List<string>();
            foreach (string stmt in logicalLines)
            {
                string trimmed = stmt.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                if (trimmed.StartsWith("//"))
                {
                    result.Add(trimmed);
                    continue;
                }

                foreach (string sub in SplitTopLevelSemicolons(trimmed))
                {
                    string s = sub.Trim();
                    if (string.IsNullOrEmpty(s)) continue;

                    Match incMatch = IncludeRegex.Match(s);
                    if (incMatch.Success)
                    {
                        string incRel = incMatch.Groups[2].Value.Trim();
                        string resolved = includeResolver?.Invoke(incRel, sourceFilePath) ?? ResolveIncludePath(incRel, sourceFilePath);
                        if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved))
                        {
                            string fullInc = ProjectMembershipIndex.SafeFullPath(resolved);
                            if (includeVisited.Add(fullInc))
                            {
                                try
                                {
                                    string incCode = File.ReadAllText(fullInc);
                                    bool incFixed = isFixedForm || IsFixedFormExtension(Path.GetExtension(fullInc));
                                    result.AddRange(PreprocessInternal(incCode, incFixed, fullInc, includeVisited, externalDefines, includeResolver));
                                }
                                finally
                                {
                                    includeVisited.Remove(fullInc);
                                }
                            }
                        }
                        else
                        {
                            result.Add("// INCLUDE '" + incRel + "' (file not found)");
                        }
                        continue;
                    }

                    result.Add(s);
                }
            }

            return result;
        }

        private static bool IsFixedFormExtension(string ext)
        {
            string lower = (ext ?? string.Empty).ToLowerInvariant();
            return lower == ".f" || lower == ".for";
        }

        private static string ResolveIncludePath(string includeFile, string currentSourcePath)
        {
            if (string.IsNullOrWhiteSpace(includeFile)) return null;
            if (Path.IsPathRooted(includeFile) && File.Exists(includeFile)) return includeFile;

            if (!string.IsNullOrEmpty(currentSourcePath))
            {
                string dir = Path.GetDirectoryName(currentSourcePath);
                for (int up = 0; up < 4 && !string.IsNullOrEmpty(dir); up++)
                {
                    string candidate = Path.Combine(dir, includeFile);
                    if (File.Exists(candidate)) return candidate;
                    dir = Path.GetDirectoryName(dir);
                }
            }
            return null;
        }

        private static string[] FilterPreprocessorLines(string[] rawLines, IEnumerable<string> externalDefines)
        {
            bool hasExtDefs = externalDefines != null && externalDefines.Any();
            bool hasAnyDirective = rawLines.Any(l => PreprocDirectiveRegex.IsMatch(l) || (hasExtDefs && DecDirectiveRegex.IsMatch(l)));
            if (!hasAnyDirective) return rawLines;

            var defines = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (externalDefines != null)
            {
                foreach (string d in externalDefines)
                {
                    if (!string.IsNullOrWhiteSpace(d)) defines[d.Trim()] = "1";
                }
            }
            var stack = new Stack<CondFrame>();
            var output = new List<string>(rawLines.Length);

            foreach (string line in rawLines)
            {
                bool parentActive = stack.Count == 0 || stack.Peek().CurrentActive;
                Match m = PreprocDirectiveRegex.Match(line);
                Match dmDec = !m.Success && hasExtDefs ? DecDirectiveRegex.Match(line) : Match.Empty;
                if (m.Success || dmDec.Success)
                {
                    Match activeMatch = m.Success ? m : dmDec;
                    string dir = Regex.Replace(activeMatch.Groups[1].Value, @"\s+", "").ToLowerInvariant();
                    string arg = activeMatch.Groups[2].Success ? activeMatch.Groups[2].Value.Trim() : string.Empty;

                    if (dir == "define" && parentActive)
                    {
                        Match dm = Regex.Match(arg, @"^([A-Za-z_]\w*)(?:\s*=?\s*(.*))?$");
                        if (dm.Success) defines[dm.Groups[1].Value] = (dm.Groups[2].Success && !string.IsNullOrWhiteSpace(dm.Groups[2].Value)) ? dm.Groups[2].Value.Trim() : "1";
                    }
                    else if (dir == "undef" && parentActive)
                    {
                        defines.Remove(arg.Trim());
                    }
                    else if (dir == "ifdef" || dir == "ifndef")
                    {
                        bool defined = defines.ContainsKey(arg.Trim());
                        bool cond = dir == "ifdef" ? defined : !defined;
                        bool active = parentActive && cond;
                        stack.Push(new CondFrame { ParentActive = parentActive, AnyBranchTaken = active, CurrentActive = active });
                    }
                    else if (dir == "if")
                    {
                        bool cond = parentActive && EvaluatePreprocExpr(arg, defines);
                        stack.Push(new CondFrame { ParentActive = parentActive, AnyBranchTaken = cond, CurrentActive = cond });
                    }
                    else if (dir == "elif" || dir == "elseif")
                    {
                        if (stack.Count > 0)
                        {
                            CondFrame f = stack.Peek();
                            if (f.ParentActive && !f.AnyBranchTaken && EvaluatePreprocExpr(arg, defines))
                            {
                                f.CurrentActive = true;
                                f.AnyBranchTaken = true;
                            }
                            else f.CurrentActive = false;
                        }
                    }
                    else if (dir == "else" && stack.Count > 0)
                    {
                        CondFrame f = stack.Peek();
                        if (f.ParentActive && !f.AnyBranchTaken)
                        {
                            f.CurrentActive = true;
                            f.AnyBranchTaken = true;
                        }
                        else f.CurrentActive = false;
                    }
                    else if (dir == "endif" && stack.Count > 0)
                    {
                        stack.Pop();
                    }
                    else if (dir == "include" && parentActive)
                    {
                        Match incArg = Regex.Match(arg, @"^[""<']([^"">']+)[""'>]");
                        output.Add(incArg.Success ? ("INCLUDE '" + incArg.Groups[1].Value.Trim() + "'") : string.Empty);
                        continue;
                    }

                    output.Add(string.Empty);
                    continue;
                }

                output.Add(parentActive ? line : string.Empty);
            }

            return output.ToArray();
        }

        private static bool EvaluatePreprocExpr(string expr, Dictionary<string, string> defines)
        {
            if (string.IsNullOrWhiteSpace(expr)) return false;
            string s = StripInlineComment(expr).Trim();
            s = Regex.Replace(s, @"defined\s*\(\s*([A-Za-z_]\w*)\s*\)", m => defines.ContainsKey(m.Groups[1].Value) ? "1" : "0", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\.TRUE\.", "1", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\.FALSE\.", "0", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\.OR\.", " || ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\.AND\.", " && ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\.NOT\.", " !", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\b([A-Za-z_]\w*)\b", m =>
            {
                string v;
                return defines.TryGetValue(m.Groups[1].Value, out v) ? v : "0";
            });
            return EvalPreprocOr(s.Trim());
        }

        private static bool EvalPreprocOr(string s)
        {
            foreach (string part in SplitPreprocTopLevel(s, "||"))
                if (EvalPreprocAnd(part.Trim())) return true;
            return false;
        }

        private static bool EvalPreprocAnd(string s)
        {
            foreach (string part in SplitPreprocTopLevel(s, "&&"))
                if (!EvalPreprocAtom(part.Trim())) return false;
            return true;
        }

        private static bool EvalPreprocAtom(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim();
            if (s.StartsWith("!")) return !EvalPreprocAtom(s.Substring(1));
            if (s.StartsWith("(") && s.EndsWith(")"))
            {
                int depth = 0; bool wrapped = true;
                for (int i = 0; i < s.Length - 1; i++)
                {
                    if (s[i] == '(') depth++;
                    else if (s[i] == ')') depth--;
                    if (depth == 0) { wrapped = false; break; }
                }
                if (wrapped) return EvalPreprocOr(s.Substring(1, s.Length - 2));
            }
            if (s.Contains("||") || s.Contains("&&")) return EvalPreprocOr(s);
            if (s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (s == "0" || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
            int iv;
            if (int.TryParse(s, out iv)) return iv != 0;
            return false;
        }

        private static List<string> SplitPreprocTopLevel(string s, string op)
        {
            var res = new List<string>();
            int p = 0, start = 0;
            for (int i = 0; i <= s.Length - op.Length; i++)
            {
                if (s[i] == '(') p++;
                else if (s[i] == ')') p = Math.Max(0, p - 1);
                else if (p == 0 && string.Compare(s, i, op, 0, op.Length, StringComparison.Ordinal) == 0)
                {
                    res.Add(s.Substring(start, i - start));
                    start = i + op.Length;
                    i += op.Length - 1;
                }
            }
            res.Add(s.Substring(start));
            return res;
        }

        private static List<string> AssembleFixedForm(string[] rawLines)
        {
            var result = new List<string>();
            var pending = new StringBuilder();
            var deferredComments = new List<string>();

            foreach (string orig in rawLines)
            {
                if (string.IsNullOrWhiteSpace(orig)) continue;

                string expanded = ExpandFixedFormTab(orig);
                char col1 = expanded.Length > 0 ? expanded[0] : ' ';
                if (col1 == 'C' || col1 == 'c' || col1 == '*' || col1 == '!' || col1 == 'D' || col1 == 'd')
                {
                    string cmt = "// " + expanded.Substring(1).Trim();
                    if (pending.Length > 0) deferredComments.Add(cmt);
                    else result.Add(cmt);
                    continue;
                }

                // Strip cols 73+ sequence numbers if cols 72..end are trailing digits/whitespace
                if (expanded.Length > 72)
                {
                    string tail = expanded.Substring(72);
                    if (Regex.IsMatch(tail, @"^\s*\d*\s*$"))
                        expanded = expanded.Substring(0, 72);
                }

                string trimmedStart = expanded.TrimStart();
                if (trimmedStart.StartsWith("!"))
                {
                    string cmt = "// " + trimmedStart.Substring(1).Trim();
                    if (pending.Length > 0) deferredComments.Add(cmt);
                    else result.Add(cmt);
                    continue;
                }

                bool isContinuation = expanded.Length > 5 && expanded[5] != ' ' && expanded[5] != '0';
                if (isContinuation && pending.Length > 0)
                {
                    string contPart = StripInlineComment(expanded.Substring(6)).Trim();
                    if (!string.IsNullOrEmpty(contPart))
                    {
                        pending.Append(' ').Append(contPart);
                    }
                    continue;
                }

                FlushPendingFixed(pending, deferredComments, result);

                string codePart = expanded.Length > 6
                    ? (expanded.Substring(0, 5).Trim() + " " + StripInlineComment(expanded.Substring(6)).Trim()).Trim()
                    : StripInlineComment(expanded).Trim();

                if (!string.IsNullOrEmpty(codePart))
                {
                    pending.Append(codePart);
                }
            }

            FlushPendingFixed(pending, deferredComments, result);
            return result;
        }

        private static void FlushPendingFixed(StringBuilder pending, List<string> deferredComments, List<string> result)
        {
            if (pending.Length > 0)
            {
                result.Add(pending.ToString().Trim());
                pending.Clear();
            }
            if (deferredComments.Count > 0)
            {
                result.AddRange(deferredComments);
                deferredComments.Clear();
            }
        }

        private static string ExpandFixedFormTab(string line)
        {
            if (string.IsNullOrEmpty(line) || line[0] != '\t') return line;
            if (line.Length > 1 && line[1] >= '1' && line[1] <= '9')
                return "     " + line.Substring(1);
            return "      " + line.Substring(1);
        }

        private static List<string> AssembleFreeForm(string[] rawLines)
        {
            var result = new List<string>();
            var cont = new StringBuilder();
            var deferredComments = new List<string>();
            bool inContinuation = false;
            bool openSingle = false;
            bool openDouble = false;

            foreach (string raw in rawLines)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    if (!inContinuation) continue;
                    if (openSingle || openDouble) cont.Append('\n');
                    continue;
                }

                if (!openSingle && !openDouble)
                {
                    string trimmedStart = raw.TrimStart();
                    if (trimmedStart.StartsWith("!"))
                    {
                        string cmt = "// " + trimmedStart.Substring(1).Trim();
                        if (inContinuation) deferredComments.Add(cmt);
                        else result.Add(cmt);
                        continue;
                    }
                }

                string working = raw;
                bool hasLeadingAmp = false;
                if (inContinuation)
                {
                    string trimmedStart = working.TrimStart();
                    if (trimmedStart.StartsWith("&"))
                    {
                        hasLeadingAmp = true;
                        working = trimmedStart.Substring(1);
                    }
                }

                string codeSlice;
                bool endsWithAmp;
                ScanFreeFormLine(working, ref openSingle, ref openDouble, out codeSlice, out endsWithAmp);

                if (inContinuation)
                {
                    if (hasLeadingAmp)
                    {
                        cont.Append(codeSlice);
                    }
                    else if (openSingle || openDouble)
                    {
                        cont.Append(codeSlice);
                    }
                    else
                    {
                        string trimmedLeft = codeSlice.TrimStart();
                        if (cont.Length > 0 && !char.IsWhiteSpace(cont[cont.Length - 1]) && trimmedLeft.Length > 0)
                            cont.Append(' ');
                        cont.Append(trimmedLeft);
                    }
                }
                else
                {
                    cont.Append(codeSlice.TrimStart());
                }

                if (endsWithAmp)
                {
                    inContinuation = true;
                }
                else
                {
                    string finished = cont.ToString().Trim();
                    cont.Clear();
                    inContinuation = false;
                    openSingle = false;
                    openDouble = false;
                    if (!string.IsNullOrEmpty(finished)) result.Add(finished);
                    if (deferredComments.Count > 0)
                    {
                        result.AddRange(deferredComments);
                        deferredComments.Clear();
                    }
                }
            }

            if (cont.Length > 0)
            {
                string leftover = cont.ToString().Trim();
                if (!string.IsNullOrEmpty(leftover)) result.Add(leftover);
            }
            if (deferredComments.Count > 0) result.AddRange(deferredComments);

            return result;
        }

        private static void ScanFreeFormLine(
            string line,
            ref bool inSingle,
            ref bool inDouble,
            out string codeSlice,
            out bool endsWithAmp)
        {
            int commentIdx = -1;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inSingle)
                {
                    if (c == '\'')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '\'') { i++; continue; }
                        inSingle = false;
                    }
                }
                else if (inDouble)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { i++; continue; }
                        inDouble = false;
                    }
                }
                else
                {
                    if (c == '\'') inSingle = true;
                    else if (c == '"') inDouble = true;
                    else if (c == '!') { commentIdx = i; break; }
                }
            }

            string beforeComment = commentIdx >= 0 ? line.Substring(0, commentIdx) : line;
            string trimmedEnd = beforeComment.TrimEnd();
            if (trimmedEnd.EndsWith("&"))
            {
                endsWithAmp = true;
                codeSlice = trimmedEnd.Substring(0, trimmedEnd.Length - 1);
            }
            else
            {
                endsWithAmp = false;
                codeSlice = trimmedEnd;
            }
        }

        public static string StripInlineComment(string line)
        {
            bool inSingle = false, inDouble = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inSingle)
                {
                    if (c == '\'')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '\'') { i++; continue; }
                        inSingle = false;
                    }
                }
                else if (inDouble)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { i++; continue; }
                        inDouble = false;
                    }
                }
                else
                {
                    if (c == '\'') inSingle = true;
                    else if (c == '"') inDouble = true;
                    else if (c == '!') return line.Substring(0, i);
                }
            }
            return line;
        }

        public static List<string> SplitTopLevelSemicolons(string input)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(input)) return result;
            int pDepth = 0, bDepth = 0, start = 0;
            bool inSingle = false, inDouble = false;

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (inSingle)
                {
                    if (c == '\'')
                    {
                        if (i + 1 < input.Length && input[i + 1] == '\'') { i++; continue; }
                        inSingle = false;
                    }
                }
                else if (inDouble)
                {
                    if (c == '"')
                    {
                        if (i + 1 < input.Length && input[i + 1] == '"') { i++; continue; }
                        inDouble = false;
                    }
                }
                else
                {
                    if (c == '\'') inSingle = true;
                    else if (c == '"') inDouble = true;
                    else if (c == '(') pDepth++;
                    else if (c == ')') pDepth = Math.Max(0, pDepth - 1);
                    else if (c == '[') bDepth++;
                    else if (c == ']') bDepth = Math.Max(0, bDepth - 1);
                    else if (c == ';' && pDepth == 0 && bDepth == 0)
                    {
                        result.Add(input.Substring(start, i - start));
                        start = i + 1;
                    }
                }
            }
            result.Add(input.Substring(start));
            return result;
        }
    }
}
