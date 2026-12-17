using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FortranToCSharp
{
    public class FortranConverter
    {
        private delegate List<string> IntrinsicCallHandler(List<RawSubArg> args, SymbolContext context, List<string> preamble);

        private sealed class RawSubArg
        {
            public string RawText { get; set; }
            public string ValueText { get; set; }
            public string KeywordName { get; set; }
        }

        private static readonly HashSet<string> BuiltInSystemModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DFLIB", "DFPORT", "DFNLS", "IFPORT", "IFCORE", "IFQWIN", "IFWIN", "DFWIN", "PORTLIB",
            "OMP_LIB", "ISO_C_BINDING", "ISO_FORTRAN_ENV", "IEEE_ARITHMETIC", "KERNEL32", "USER32",
            "IMSL", "NUMERICAL_LIBRARIES", "MKL95_BLAS", "MKL95_LAPACK"
        };

        private static readonly Regex ModuleStartRegex = new Regex(@"^MODULE\s+([A-Za-z_][A-Za-z0-9_$]*)$", RegexOptions.IgnoreCase);
        private static readonly Regex ProgramStartRegex = new Regex(@"^PROGRAM\s+([A-Za-z_][A-Za-z0-9_$]*)$", RegexOptions.IgnoreCase);
        private static readonly Regex UseRegex = new Regex(@"^USE(?:\s*,\s*(?:INTRINSIC|NON_INTRINSIC)\s*::|\s+)\s*([A-Za-z_][A-Za-z0-9_$]*)(?:\s*,\s*(.*))?$", RegexOptions.IgnoreCase);
        private static readonly Regex NumericLabelRegex = new Regex(@"^(\d+)\s+(.+)$");
        private static readonly Regex FormatStmtRegex = new Regex(@"^FORMAT\s*(\(.+\))$", RegexOptions.IgnoreCase);
        private static readonly Regex AllocateRegex = new Regex(@"^ALLOCATE\s*\((.+)\)$", RegexOptions.IgnoreCase);
        private static readonly Regex DeallocateRegex = new Regex(@"^DEALLOCATE\s*\((.+)\)$", RegexOptions.IgnoreCase);
        private static readonly Regex NullifyRegex = new Regex(@"^NULLIFY\s*\((.+)\)$", RegexOptions.IgnoreCase);
        private static readonly Regex SelectCaseRegex = new Regex(@"^(?:([A-Za-z_]\w*)\s*:\s*)?SELECT\s*CASE\s*\((.+)\)$", RegexOptions.IgnoreCase);
        private static readonly Regex CaseRegex = new Regex(@"^CASE\s*\((.+)\)(?:\s+[A-Za-z_]\w*)?$", RegexOptions.IgnoreCase);
        private static readonly Regex CaseDefaultRegex = new Regex(@"^CASE\s*DEFAULT(?:\s+[A-Za-z_]\w*)?$", RegexOptions.IgnoreCase);
        private static readonly Regex EndSelectRegex = new Regex(@"^END\s*SELECT(?:\s+[A-Za-z_]\w*)?$", RegexOptions.IgnoreCase);
        private static readonly Regex AssociateRegex = new Regex(@"^(?:([A-Za-z_]\w*)\s*:\s*)?ASSOCIATE\s*\((.+)\)$", RegexOptions.IgnoreCase);
        private static readonly Regex EndAssociateRegex = new Regex(@"^END\s*ASSOCIATE(?:\s+[A-Za-z_]\w*)?$", RegexOptions.IgnoreCase);
        private static readonly Regex DoLabelLoopRegex = new Regex(@"^(?:([A-Za-z_]\w*)\s*:\s*)?DO\s+(\d+)\s*,?\s*([A-Za-z_][A-Za-z0-9_$]*)\s*=\s*(.+)$", RegexOptions.IgnoreCase);
        private static readonly Regex DoLoopRegex = new Regex(@"^(?:([A-Za-z_]\w*)\s*:\s*)?DO\s+([A-Za-z_][A-Za-z0-9_$]*)\s*=\s*(.+)$", RegexOptions.IgnoreCase);
        private static readonly Regex DoWhileRegex = new Regex(@"^(?:([A-Za-z_]\w*)\s*:\s*)?DO\s+WHILE\s*\((.+)\)$", RegexOptions.IgnoreCase);
        private static readonly Regex DoForeverRegex = new Regex(@"^(?:([A-Za-z_]\w*)\s*:\s*)?DO$", RegexOptions.IgnoreCase);
        private static readonly Regex IfThenRegex = new Regex(@"^(?:([A-Za-z_]\w*)\s*:\s*)?IF\s*\((.+)\)\s*THEN$", RegexOptions.IgnoreCase);
        private static readonly Regex ElseIfRegex = new Regex(@"^ELSE\s*IF\s*\((.+)\)\s*THEN(?:\s+[A-Za-z_]\w*)?$", RegexOptions.IgnoreCase);
        private static readonly Regex ElseRegex = new Regex(@"^ELSE(?:\s+(?!WHERE\b)[A-Za-z_]\w*)?$", RegexOptions.IgnoreCase);
        private static readonly Regex EndIfDoRegex = new Regex(@"^END\s*(IF|DO)(?:\s+[A-Za-z_]\w*)?$", RegexOptions.IgnoreCase);
        private static readonly Regex GotoRegex = new Regex(@"^GO\s*TO\s+(\d+)$", RegexOptions.IgnoreCase);
        private static readonly Regex ComputedGotoRegex = new Regex(@"^GO\s*TO\s*\(([^)]+)\)\s*,?\s*(.+)$", RegexOptions.IgnoreCase);
        private static readonly Regex PrintStmtRegex = new Regex(@"^PRINT\s+(\*|'[^']*'|""[^""]*""|\w+)\s*(?:,\s*(.*))?$", RegexOptions.IgnoreCase);
        private static readonly Regex ListDirectedConsoleReadRegex = new Regex(@"^READ\s*\*\s*,?\s*(.*)$", RegexOptions.IgnoreCase);
        private static readonly Regex RewindFlushRegex = new Regex(@"^(REWIND|FLUSH|BACKSPACE|ENDFILE)\s*(?:\((.+)\)|(\w+))$", RegexOptions.IgnoreCase);
        private static readonly Regex CallRegex = new Regex(@"^CALL\s+([A-Za-z_][A-Za-z0-9_$]*)\s*(?:\((.*)\))?$", RegexOptions.IgnoreCase);
        private static readonly Regex ParameterStmtRegex = new Regex(@"^PARAMETER\s*(?:\((.+)\)|([A-Za-z_][A-Za-z0-9_$]*\s*=.*))$", RegexOptions.IgnoreCase);
        private static readonly Regex DimensionStmtRegex = new Regex(@"^DIMENSION(?:\s*::|\s+)\s*(.+)$", RegexOptions.IgnoreCase);
        private static readonly Regex CommonStmtRegex = new Regex(@"^COMMON\s*(?:/\s*([A-Za-z_]\w*)?\s*/)?\s*(.+)$", RegexOptions.IgnoreCase);
        private static readonly Regex DataStmtRegex = new Regex(@"^DATA\s+(.+)$", RegexOptions.IgnoreCase);
        private static readonly Regex EquivalenceStmtRegex = new Regex(@"^EQUIVALENCE\s+(.+)$", RegexOptions.IgnoreCase);
        private static readonly Regex ImplicitStmtRegex = new Regex(@"^IMPLICIT\s+(.+)$", RegexOptions.IgnoreCase);
        private static readonly Regex EntryStmtRegex = new Regex(@"^ENTRY\s+([A-Za-z_][A-Za-z0-9_$]*)\s*(?:\(([^)]*)\))?$", RegexOptions.IgnoreCase);
        private static readonly Regex StandaloneAttrRegex = new Regex(@"^(ALLOCATABLE|OPTIONAL|SAVE|INTENT\s*\(\s*(?:INOUT|IN|OUT)\s*\)|POINTER|TARGET|EXTERNAL|INTRINSIC|PUBLIC|PRIVATE)(?:\s*::\s*|\s+(?![=(%]))(.+)$", RegexOptions.IgnoreCase);

        private readonly Dictionary<string, IntrinsicCallHandler> _intrinsicSubroutines;
        private readonly ProjectMembershipIndex _projectIndex = new ProjectMembershipIndex();
        private readonly Dictionary<string, List<ModuleDefinition>> _modulesByName = new Dictionary<string, List<ModuleDefinition>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ModuleDefinition> _modulesByFileAndName = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<SubroutineSignature>> _globalProcedures = new Dictionary<string, List<SubroutineSignature>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<DerivedTypeInfo>> _globalTypesByName = new Dictionary<string, List<DerivedTypeInfo>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CommonBlockInfo> _commonBlocks = new Dictionary<string, CommonBlockInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _fileNamespaces = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _fileFallbackClasses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _fileProgramNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<string>> _fileStandaloneProcNames = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _scalarRefDerivedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _ambiguousModuleClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _ambiguousSymbolNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _globalClassOrTypeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _emittedStubKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private bool _isBatchMode;
        private bool _batchFinalized;
        private int _tempVarCounter;
        private int _caseVarCounter;
        private bool _usesRuntimeHelpers;
        private bool _usesFileIoHelpers;

        public bool MapRealToFloat { get; set; }
        public bool RewriteInteropPointers { get; set; } = true;
        public bool UsedRuntimeHelpers { get { return _usesRuntimeHelpers; } }
        public bool UsedFileIoHelpers { get { return _usesFileIoHelpers; } }
        public bool HasCommonBlocks { get { return _commonBlocks.Count > 0; } }

        public string BuildStandaloneRuntimeFile() { return FortranHelperTemplates.BuildStandaloneRuntimeFile(); }
        public string BuildStandaloneFileIoFile() { return FortranHelperTemplates.BuildStandaloneFileIoFile(); }

        private FortranExpressionParser _exprParser;

        public FortranConverter()
        {
            _intrinsicSubroutines = new Dictionary<string, IntrinsicCallHandler>(StringComparer.OrdinalIgnoreCase)
            {
                ["c_f_pointer"] = (args, ctx, pre) =>
                    (RewriteInteropPointers && args.Count >= 2)
                        ? new List<string> { "// Managed parameter bound directly: " + args[1].ValueText + " (replaced c_f_pointer)" }
                        : null,
                ["GETENV"] = HandleGetEnv,
                ["GET_ENVIRONMENT_VARIABLE"] = HandleGetEnv,
                ["GETENVQQ"] = HandleGetEnv,
                ["CPU_TIME"] = (args, ctx, pre) =>
                {
                    if (args.Count < 1) return null;
                    ExprResult lhs = ParseExpr(args[0].ValueText, ctx, null, pre, false);
                    string rhs = lhs.ElementType == "float" ? "(float)(Environment.TickCount / 1000.0)" : "(Environment.TickCount / 1000.0)";
                    return new List<string> { lhs.Code + " = " + rhs + ";" };
                },
                ["RANDOM_NUMBER"] = (args, ctx, pre) =>
                {
                    if (args.Count < 1) return null;
                    ExprResult lhs = ParseExpr(args[0].ValueText, ctx, null, pre, false);
                    string rhs = lhs.ElementType == "float" ? "(float)new Random().NextDouble()" : "new Random().NextDouble()";
                    return new List<string> { lhs.Code + " = " + rhs + ";" };
                },
                ["RANDOM_SEED"] = (args, ctx, pre) => new List<string> { "// RANDOM_SEED initialized" },
                ["SYSTEM_CLOCK"] = (args, ctx, pre) =>
                {
                    var list = new List<string>();
                    if (args.Count >= 1) list.Add(Expr(args[0].ValueText, ctx, "int", pre) + " = Environment.TickCount;");
                    if (args.Count >= 2) list.Add(Expr(args[1].ValueText, ctx, "int", pre) + " = 1000;");
                    if (args.Count >= 3) list.Add(Expr(args[2].ValueText, ctx, "int", pre) + " = int.MaxValue;");
                    return list;
                },
                ["DATE_AND_TIME"] = (args, ctx, pre) =>
                {
                    var list = new List<string>();
                    var dArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "DATE", StringComparison.OrdinalIgnoreCase)) ?? (args.Count >= 1 && string.IsNullOrEmpty(args[0].KeywordName) ? args[0] : null);
                    var tArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "TIME", StringComparison.OrdinalIgnoreCase)) ?? (args.Count >= 2 && string.IsNullOrEmpty(args[1].KeywordName) ? args[1] : null);
                    Action<RawSubArg, string> assignStr = (arg, fmtExpr) =>
                    {
                        if (arg == null || string.IsNullOrEmpty(arg.ValueText)) return;
                        if (GetExprParser().TryParseStringWriteTarget(arg.ValueText, ctx, pre, out string strTgt, out string s1, out string e1, out string fLen, out bool isSub) && isSub)
                        {
                            _usesRuntimeHelpers = true;
                            list.Add(strTgt + " = SetSubstring(" + strTgt + ", " + s1 + ", " + e1 + ", " + fmtExpr + ", " + (string.IsNullOrEmpty(fLen) ? "-1" : fLen) + ");");
                        }
                        else
                        {
                            list.Add(Expr(arg.ValueText, ctx, "string", pre) + " = " + fmtExpr + ";");
                        }
                    };
                    assignStr(dArg, "DateTime.Now.ToString(\"yyyyMMdd\")");
                    assignStr(tArg, "DateTime.Now.ToString(\"HHmmss.fff\")");
                    return list.Count > 0 ? list : new List<string> { "// DATE_AND_TIME()" };
                },
                ["GET_COMMAND_ARGUMENT"] = HandleGetArg,
                ["GETARG"] = HandleGetArg,
                ["EXIT"] = (args, ctx, pre) => new List<string> { "Environment.Exit(" + (args.Count >= 1 ? Expr(args[0].ValueText, ctx, "int", pre) : "0") + ");" },
                ["MOVE_ALLOC"] = (args, ctx, pre) =>
                    args.Count >= 2
                        ? new List<string> { Expr(args[1].ValueText, ctx, null, pre) + " = " + Expr(args[0].ValueText, ctx, null, pre) + "; " + Expr(args[0].ValueText, ctx, null, pre) + " = null;" }
                        : null
            };
        }

        private FortranExpressionParser GetExprParser()
        {
            if (_exprParser == null)
            {
                _exprParser = new FortranExpressionParser(
                    () => "_tmp" + (_tempVarCounter++),
                    () => { _usesRuntimeHelpers = true; },
                    () => { _usesFileIoHelpers = true; },
                    MapRealToFloat,
                    RewriteInteropPointers,
                    ResolveGlobalOrImportedSubroutine,
                    QualifyModuleMember,
                    ResolveGenericOverloadForParser,
                    QualifyTypeForEmit,
                    ResolveExternalConstForLength);
            }
            return _exprParser;
        }

        private string QualifyTypeForEmit(SymbolContext ctx, string elementType, bool isArray = false, int rank = 0)
        {
            if (string.IsNullOrEmpty(elementType)) return elementType;
            string baseName = elementType;
            if (baseName != "int" && baseName != "long" && baseName != "float" && baseName != "double" &&
                baseName != "bool" && baseName != "string" && baseName != "object" && baseName != "void" &&
                baseName != "FortranComplex" && baseName != "Action" &&
                !baseName.StartsWith("Action<", StringComparison.Ordinal) &&
                !baseName.StartsWith("Func<", StringComparison.Ordinal))
            {
                ModuleDefinition ownerMod = null;
                if (ctx != null)
                {
                    DerivedTypeInfo dt = ctx.ResolveType(baseName, out ownerMod);
                    if (dt != null && !string.IsNullOrEmpty(dt.Name))
                    {
                        baseName = dt.Name;
                    }
                    else
                    {
                        ctx.ResolveAbstractInterface(baseName, out ownerMod);
                    }
                    if (ownerMod == null && dt == null)
                    {
                        DerivedTypeInfo gdt = ResolveDerivedTypeGlobal(baseName, null, ctx.SourceFilePath);
                        if (gdt != null && !string.IsNullOrEmpty(gdt.OwnerModule))
                        {
                            baseName = gdt.Name;
                            ownerMod = ResolveModuleDefinition(gdt.OwnerModule, ctx.SourceFilePath, null);
                        }
                    }
                }
                if (ownerMod != null)
                {
                    bool shadowedByVar = ctx != null && (ctx.ResolveVar(baseName) != null || ctx.LocalVars.ContainsKey(baseName));
                    baseName = (shadowedByVar && !(_ambiguousModuleClasses.Contains(ownerMod.CSharpClassName) || _ambiguousSymbolNames.Contains(baseName)))
                        ? (ownerMod.NamespaceName + "." + ownerMod.CSharpClassName + "." + baseName)
                        : QualifyModuleMember(ctx, ownerMod, baseName);
                }
            }
            if (!isArray) return baseName;
            return rank <= 1 ? (baseName + "[]") : (baseName + "[" + new string(',', rank - 1) + "]");
        }

        private string ResolveExternalConstForLength(string ident, SymbolContext ctx)
        {
            if (string.IsNullOrWhiteSpace(ident)) return null;
            string callerFile = ctx != null ? ctx.SourceFilePath : null;
            string callerDir = string.IsNullOrEmpty(callerFile) ? string.Empty : (Path.GetDirectoryName(callerFile) ?? string.Empty);

            ModuleDefinition bestMod = null;
            VariableInfo bestVar = null;
            int bestScore = int.MinValue;

            foreach (var list in _modulesByName.Values)
            {
                foreach (var mod in list)
                {
                    if (!mod.Vars.TryGetValue(ident, out VariableInfo mv)) continue;
                    int score = mv.IsConst ? 500 : 0;
                    if (!string.IsNullOrEmpty(callerFile) && !string.IsNullOrEmpty(mod.SourceFilePath))
                    {
                        if (_projectIndex.ShareProject(callerFile, mod.SourceFilePath)) score += 1000;
                        if (string.Equals(callerDir, Path.GetDirectoryName(mod.SourceFilePath) ?? string.Empty, StringComparison.OrdinalIgnoreCase)) score += 300;
                    }
                    if (ctx != null && ctx.VisibleVarOwners != null && ctx.VisibleVarOwners.Values.Contains(mod)) score += 2000;
                    if (score > bestScore) { bestScore = score; bestMod = mod; bestVar = mv; }
                }
            }
            if (bestMod != null && bestVar != null)
            {
                return bestMod.NamespaceName + "." + bestMod.CSharpClassName + "." + bestVar.Name;
            }
            return null;
        }


        private string QualifyModuleMember(SymbolContext ctx, ModuleDefinition ownerMod, string memberCsName)
        {
            if (ownerMod == null) return memberCsName;
            if (ctx != null && !string.IsNullOrEmpty(ctx.CurrentModule) &&
                string.Equals(ownerMod.Name, ctx.CurrentModule, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(ownerMod.NamespaceName, ctx.CurrentNamespace, StringComparison.OrdinalIgnoreCase))
            {
                return memberCsName;
            }
            if (ctx != null)
            {
                ctx.ReferencedExternalModules.Add(ownerMod.Name);
                ctx.ReferencedExternalClasses.Add(ownerMod.NamespaceName + "::" + ownerMod.CSharpClassName);
            }
            if (_ambiguousModuleClasses.Contains(ownerMod.CSharpClassName) || _ambiguousSymbolNames.Contains(memberCsName) || _globalClassOrTypeNames.Contains(memberCsName))
            {
                return ownerMod.NamespaceName + "." + ownerMod.CSharpClassName + "." + memberCsName;
            }
            return memberCsName;
        }

        private SubroutineSignature ResolveGenericOverloadForParser(string genName, List<ExprResult> probeArgs, List<string> kws, SymbolContext ctx)
        {
            List<string> procs = ctx.ResolveGenericInterface(genName, out ModuleDefinition genOwner);
            if (procs == null || procs.Count == 0) return null;
            return PickBestGenericOverload(procs, probeArgs, kws, ctx, genOwner);
        }

        private SubroutineSignature PickBestGenericOverload(List<string> procNames, List<ExprResult> argResults, List<string> argKeywords, SymbolContext ctx, ModuleDefinition genOwner)
        {
            SubroutineSignature best = null;
            int bestScore = int.MinValue;
            foreach (string procName in procNames)
            {
                SubroutineSignature cand = ctx.ResolveSubroutine(procName, out _);
                if (cand == null && genOwner != null) genOwner.Subroutines.TryGetValue(procName, out cand);
                if (cand == null) continue;

                int maxAllowed = cand.Parameters.Count;
                if (argResults.Count > maxAllowed) continue;

                bool allKeywordsMatch = true;
                for (int k = 0; k < argKeywords.Count; k++)
                {
                    if (!string.IsNullOrEmpty(argKeywords[k]) &&
                        cand.Parameters.FindIndex(p => string.Equals(p.RawName ?? p.Name, argKeywords[k], StringComparison.OrdinalIgnoreCase)) < 0)
                    {
                        allKeywordsMatch = false;
                        break;
                    }
                }
                if (!allKeywordsMatch) continue;

                int pos = 0;
                var boundSlot = new bool[cand.Parameters.Count];
                for (int k = 0; k < argResults.Count; k++)
                {
                    int target = -1;
                    if (k < argKeywords.Count && !string.IsNullOrEmpty(argKeywords[k]))
                        target = cand.Parameters.FindIndex(p => string.Equals(p.RawName ?? p.Name, argKeywords[k], StringComparison.OrdinalIgnoreCase));
                    else
                    {
                        while (pos < boundSlot.Length && boundSlot[pos]) pos++;
                        if (pos < boundSlot.Length) target = pos++;
                    }
                    if (target < 0) { allKeywordsMatch = false; break; }
                    boundSlot[target] = true;
                }
                if (!allKeywordsMatch) continue;
                bool missingReq = false;
                for (int p = 0; p < cand.Parameters.Count; p++)
                    if (!cand.Parameters[p].IsOptional && !boundSlot[p]) { missingReq = true; break; }
                if (missingReq) continue;

                int score = 0;
                pos = 0;
                var used = new bool[cand.Parameters.Count];
                for (int k = 0; k < argResults.Count; k++)
                {
                    int target = -1;
                    if (k < argKeywords.Count && !string.IsNullOrEmpty(argKeywords[k]))
                        target = cand.Parameters.FindIndex(p => string.Equals(p.RawName ?? p.Name, argKeywords[k], StringComparison.OrdinalIgnoreCase));
                    else
                    {
                        while (pos < used.Length && used[pos]) pos++;
                        target = pos++;
                    }
                    used[target] = true;
                    SubroutineParameter cp = cand.Parameters[target];
                    ExprResult ar = argResults[k];
                    if (ar == null) continue;
                    if (cp.IsArray != ar.IsArray)
                    {
                        score -= 50;
                        continue;
                    }
                    if (cp.IsArray && cp.Rank != ar.Rank) score -= 40;
                    if (string.Equals(cp.ElementType, ar.ElementType, StringComparison.OrdinalIgnoreCase)) score += 100;
                    else if ((cp.ElementType == "double" || cp.ElementType == "float") && ar.ElementType == "int") score += 25;
                    else if (cp.ElementType == "double" && ar.ElementType == "float") score += 40;
                    else score -= 300;
                }
                score -= (cand.Parameters.Count - argResults.Count);
                if (score > bestScore) { bestScore = score; best = cand; }
            }
            return best;
        }

        private string ExprIntDim(string raw, SymbolContext ctx, List<string> preamble = null)
        {
            ExprResult r = ParseExpr(raw, ctx, "int", preamble);
            if (r.ElementType == "double" || r.ElementType == "float") return "(int)(" + r.Code + ")";
            if (r.ElementType == "bool") return "((" + r.Code + ") ? -1 : 0)";
            return r.Code;
        }

        private string Expr(string raw, SymbolContext ctx, string expectedType = null, List<string> preamble = null)
        {
            return GetExprParser().ConvertExpression(raw, ctx, expectedType, preamble);
        }

        private ExprResult ParseExpr(string raw, SymbolContext ctx, string expectedType = null, List<string> preamble = null, bool allowLambda = true)
        {
            return GetExprParser().ParseExpression(raw, ctx, expectedType, preamble, allowLambda);
        }

        private List<string> HandleGetEnv(List<RawSubArg> args, SymbolContext ctx, List<string> pre)
        {
            if (args.Count < 2) return null;
            RawSubArg nameArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "NAME", StringComparison.OrdinalIgnoreCase)) ?? (string.IsNullOrEmpty(args[0].KeywordName) ? args[0] : null);
            RawSubArg valArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "VALUE", StringComparison.OrdinalIgnoreCase)) ?? (args.Count >= 2 && string.IsNullOrEmpty(args[1].KeywordName) ? args[1] : null);
            RawSubArg lenArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "LENGTH", StringComparison.OrdinalIgnoreCase)) ?? (args.Count >= 3 && string.IsNullOrEmpty(args[2].KeywordName) ? args[2] : null);
            RawSubArg statArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "STATUS", StringComparison.OrdinalIgnoreCase)) ?? (args.Count >= 4 && string.IsNullOrEmpty(args[3].KeywordName) ? args[3] : null);
            if (nameArg == null) return null;
            var list = new List<string>();
            string evTmp = "_env" + (_tempVarCounter++);
            list.Add("string " + evTmp + " = Environment.GetEnvironmentVariable((" + Expr(nameArg.ValueText, ctx, "string", pre) + ").Trim());");
            if (valArg != null) list.Add(Expr(valArg.ValueText, ctx, "string", pre) + " = " + evTmp + " ?? string.Empty;");
            if (lenArg != null) list.Add(Expr(lenArg.ValueText, ctx, "int", pre) + " = (" + evTmp + " ?? string.Empty).Length;");
            if (statArg != null) list.Add(Expr(statArg.ValueText, ctx, "int", pre) + " = " + evTmp + " == null ? 1 : 0;");
            return list;
        }

        private List<string> HandleGetArg(List<RawSubArg> args, SymbolContext ctx, List<string> pre)
        {
            if (args.Count < 2) return null;
            RawSubArg numArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "NUMBER", StringComparison.OrdinalIgnoreCase)) ?? (string.IsNullOrEmpty(args[0].KeywordName) ? args[0] : null);
            RawSubArg valArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "VALUE", StringComparison.OrdinalIgnoreCase)) ?? (args.Count >= 2 && string.IsNullOrEmpty(args[1].KeywordName) ? args[1] : null);
            RawSubArg lenArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "LENGTH", StringComparison.OrdinalIgnoreCase)) ?? (args.Count >= 3 && string.IsNullOrEmpty(args[2].KeywordName) ? args[2] : null);
            RawSubArg statArg = args.FirstOrDefault(a => string.Equals(a.KeywordName, "STATUS", StringComparison.OrdinalIgnoreCase)) ?? (args.Count >= 4 && string.IsNullOrEmpty(args[3].KeywordName) ? args[3] : null);
            if (numArg == null) return null;
            var list = new List<string>();
            string idxTmp = "_argi" + (_tempVarCounter++);
            string valTmp = "_argv" + (_tempVarCounter++);
            list.Add("int " + idxTmp + " = " + Expr(numArg.ValueText, ctx, "int", pre) + ";");
            list.Add("string " + valTmp + " = (" + idxTmp + " >= 0 && " + idxTmp + " < Environment.GetCommandLineArgs().Length) ? Environment.GetCommandLineArgs()[" + idxTmp + "] : null;");
            if (valArg != null) list.Add(Expr(valArg.ValueText, ctx, "string", pre) + " = " + valTmp + " ?? string.Empty;");
            if (lenArg != null) list.Add(Expr(lenArg.ValueText, ctx, "int", pre) + " = (" + valTmp + " ?? string.Empty).Length;");
            if (statArg != null) list.Add(Expr(statArg.ValueText, ctx, "int", pre) + " = " + valTmp + " == null ? -1 : 0;");
            return list;
        }

        public void BeginBatchRegistration(string rootInputDir)
        {
            _isBatchMode = true;
            _batchFinalized = false;
            _modulesByName.Clear();
            _modulesByFileAndName.Clear();
            _globalProcedures.Clear();
            _globalTypesByName.Clear();
            _commonBlocks.Clear();
            _fileNamespaces.Clear();
            _fileFallbackClasses.Clear();
            _fileProgramNames.Clear();
            _fileStandaloneProcNames.Clear();
            _scalarRefDerivedTypes.Clear();
            _ambiguousModuleClasses.Clear();
            _ambiguousSymbolNames.Clear();
            _globalClassOrTypeNames.Clear();
            _projectIndex.IndexDirectory(rootInputDir);
        }

        public void RegisterSignatures(string fortranCode, bool isFixedForm)
        {
            RegisterFile(null, fortranCode, "ConvertedProgram", isFixedForm);
        }

        public void RegisterFile(string filePath, string fortranCode, string fallbackClassName, bool isFixedForm)
        {
            string normPath = string.IsNullOrEmpty(filePath) ? string.Empty : ProjectMembershipIndex.SafeFullPath(filePath);
            string sanitizedFallback = FortranIdentifierHelper.SanitizeTypeOrNamespaceName(fallbackClassName);
            List<string> defines = _projectIndex.GetDefinesForFile(normPath);
            List<string> statements = FortranPreprocessor.Preprocess(fortranCode, isFixedForm, filePath, defines, _projectIndex.ResolveIncludeFile);

            // Detect explicit PROGRAM name & top-level procedure names to avoid CS0542 / Main collisions
            string explicitProg = null;
            var standaloneProcs = new List<string>();
            int idx = 0;
            while (idx < statements.Count)
            {
                string line = statements[idx].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//")) { idx++; continue; }
                if (ModuleStartRegex.IsMatch(line) && !IsModuleProcedureLine(line))
                {
                    idx = FindBlockEnd(statements, idx, "MODULE") + 1;
                    continue;
                }
                Match pm = ProgramStartRegex.Match(line);
                if (pm.Success)
                {
                    explicitProg = FortranIdentifierHelper.SanitizeTypeOrNamespaceName(pm.Groups[1].Value);
                    idx = FindBlockEnd(statements, idx, "PROGRAM") + 1;
                    continue;
                }
                if (TryParseSubroutineHeader(line, out string subName, out _))
                {
                    standaloneProcs.Add(FortranIdentifierHelper.SanitizeIdentifier(subName));
                    idx = FindBlockEnd(statements, idx, "SUBROUTINE") + 1;
                    continue;
                }
                if (TryParseFunctionHeader(line, out _, out _, out string fnName, out _, out _))
                {
                    standaloneProcs.Add(FortranIdentifierHelper.SanitizeIdentifier(fnName));
                    idx = FindBlockEnd(statements, idx, "FUNCTION") + 1;
                    continue;
                }
                idx++;
            }

            string resolvedClass = !string.IsNullOrEmpty(explicitProg) ? explicitProg : sanitizedFallback;
            if (string.Equals(resolvedClass, "Main", StringComparison.Ordinal))
            {
                resolvedClass = string.Equals(sanitizedFallback, "Main", StringComparison.OrdinalIgnoreCase)
                    ? "Main_Program"
                    : (sanitizedFallback + "_Program");
            }
            if (standaloneProcs.Any(p => string.Equals(p, resolvedClass, StringComparison.OrdinalIgnoreCase)))
            {
                resolvedClass += "_Unit";
            }

            if (!string.IsNullOrEmpty(normPath))
            {
                _fileFallbackClasses[normPath] = resolvedClass;
                if (!string.IsNullOrEmpty(explicitProg)) _fileProgramNames[normPath] = resolvedClass;
                _fileStandaloneProcNames[normPath] = standaloneProcs;
            }
            PreScanUnits(statements, normPath, resolvedClass);
        }

        public void FinalizeBatchRegistration()
        {
            _batchFinalized = true;
            var usedModKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Disambiguate colliding modules by folder namespace
            foreach (var kvp in _modulesByName)
            {
                if (kvp.Value.Count <= 1)
                {
                    if (kvp.Value.Count == 1)
                    {
                        var mod = kvp.Value[0];
                        mod.NamespaceName = "ConvertedFortran";
                        EnsureModuleClassNameDoesNotCollideWithMembers(mod);
                        usedModKeys.Add(mod.NamespaceName + "::" + mod.CSharpClassName);
                    }
                    continue;
                }

                foreach (ModuleDefinition mod in kvp.Value)
                {
                    EnsureModuleClassNameDoesNotCollideWithMembers(mod);
                    mod.NamespaceName = _projectIndex.ComputeUniqueNamespace(mod.SourceFilePath, mod.CSharpClassName, usedModKeys);
                    foreach (var sub in mod.Subroutines.Values) sub.OwnerNamespace = mod.NamespaceName;
                    foreach (var t in mod.Types.Values) t.OwnerNamespace = mod.NamespaceName;
                }
            }

            // Disambiguate colliding standalone file classes
            var classGroups = _fileFallbackClasses
                .GroupBy(kv => kv.Value, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var usedClassKeys = new HashSet<string>(usedModKeys, StringComparer.OrdinalIgnoreCase);
            foreach (var grp in classGroups)
            {
                var entries = grp.ToList();
                if (entries.Count <= 1)
                {
                    string fPath = entries[0].Key;
                    string cls = entries[0].Value;
                    string ns = usedClassKeys.Contains("ConvertedFortran::" + cls)
                        ? _projectIndex.ComputeUniqueNamespace(fPath, cls, usedClassKeys)
                        : "ConvertedFortran";
                    usedClassKeys.Add(ns + "::" + cls);
                    _fileNamespaces[fPath] = ns;
                }
                else
                {
                    foreach (var entry in entries)
                    {
                        string ns = _projectIndex.ComputeUniqueNamespace(entry.Key, entry.Value, usedClassKeys);
                        _fileNamespaces[entry.Key] = ns;
                    }
                }
            }

            // Update owner namespaces & classes on global procedures
            // Ensure no class in parent namespace N collides with a child namespace N.Child
            bool nsConflictChanged = true;
            for (int guard = 0; guard < 4 && nsConflictChanged; guard++)
            {
                nsConflictChanged = false;
                var nsPrefixSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Action<string> addNsSegments = (nsVal) =>
                {
                    if (string.IsNullOrEmpty(nsVal)) return;
                    string[] segs = nsVal.Split('.');
                    for (int si = 1; si < segs.Length; si++)
                    {
                        string parent = string.Join(".", segs, 0, si);
                        nsPrefixSet.Add(parent + "::" + segs[si]);
                    }
                };

                foreach (var modList in _modulesByName.Values)
                    foreach (var m in modList)
                        addNsSegments(m.NamespaceName);
                foreach (var fns in _fileNamespaces.Values)
                    addNsSegments(fns);

                foreach (var modList in _modulesByName.Values)
                {
                    foreach (var m in modList)
                    {
                        if (nsPrefixSet.Contains(m.NamespaceName + "::" + m.CSharpClassName))
                        {
                            m.NamespaceName = _projectIndex.ComputeUniqueNamespace(m.SourceFilePath, m.CSharpClassName, usedClassKeys);
                            foreach (var sub in m.Subroutines.Values) sub.OwnerNamespace = m.NamespaceName;
                            foreach (var t in m.Types.Values) t.OwnerNamespace = m.NamespaceName;
                            nsConflictChanged = true;
                        }
                    }
                }

                var fileKeys = _fileNamespaces.Keys.ToList();
                foreach (string fPath in fileKeys)
                {
                    string fCls;
                    if (!_fileFallbackClasses.TryGetValue(fPath, out fCls)) continue;
                    string fNs = _fileNamespaces[fPath];
                    if (nsPrefixSet.Contains(fNs + "::" + fCls))
                    {
                        _fileNamespaces[fPath] = _projectIndex.ComputeUniqueNamespace(fPath, fCls, usedClassKeys);
                        nsConflictChanged = true;
                    }
                }
            }

            foreach (var list in _globalProcedures.Values)
            {
                foreach (var sig in list)
                {
                    string ns;
                    if (!string.IsNullOrEmpty(sig.SourceFilePath) && _fileNamespaces.TryGetValue(sig.SourceFilePath, out ns))
                        sig.OwnerNamespace = ns;
                    else
                        sig.OwnerNamespace = "ConvertedFortran";
                    string fc;
                    if (!string.IsNullOrEmpty(sig.SourceFilePath) && _fileFallbackClasses.TryGetValue(sig.SourceFilePath, out fc))
                        sig.OwnerClass = fc;
                }
            }

            // Collect ambiguous module classes & symbol names for clean cross-module qualification
            var modClassCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var symModuleOwners = new Dictionary<string, HashSet<ModuleDefinition>>(StringComparer.OrdinalIgnoreCase);
            Action<string, ModuleDefinition> trackSym = (s, ownerMod) =>
            {
                if (string.IsNullOrEmpty(s)) return;
                HashSet<ModuleDefinition> owners;
                if (!symModuleOwners.TryGetValue(s, out owners))
                {
                    owners = new HashSet<ModuleDefinition>();
                    symModuleOwners[s] = owners;
                }
                owners.Add(ownerMod);
            };
            foreach (var list in _modulesByName.Values)
            {
                foreach (var mod in list)
                {
                    int mc;
                    modClassCount.TryGetValue(mod.CSharpClassName, out mc);
                    modClassCount[mod.CSharpClassName] = mc + 1;

                    foreach (var v in mod.Vars.Values) { trackSym(v.RawName ?? v.Name, mod); trackSym(v.Name, mod); }
                    foreach (var s in mod.Subroutines.Values) { trackSym(s.RawName ?? s.Name, mod); trackSym(s.Name, mod); }
                    foreach (var t in mod.Types.Values) { trackSym(t.RawName ?? t.Name, mod); trackSym(t.Name, mod); }
                    foreach (var g in mod.GenericInterfaces.Keys) { trackSym(g, mod); }
                    foreach (var a in mod.AbstractInterfaces.Keys) { trackSym(a, mod); }
                }
            }
            foreach (var kv in modClassCount) if (kv.Value > 1) _ambiguousModuleClasses.Add(kv.Key);
            foreach (var kv in symModuleOwners) if (kv.Value.Count > 1) _ambiguousSymbolNames.Add(kv.Key);
            foreach (string fc in _fileFallbackClasses.Values) if (!string.IsNullOrEmpty(fc)) _globalClassOrTypeNames.Add(fc);
            foreach (string pn in _fileProgramNames.Values) if (!string.IsNullOrEmpty(pn)) _globalClassOrTypeNames.Add(pn);
            foreach (string tn in _globalTypesByName.Keys) if (!string.IsNullOrEmpty(tn)) _globalClassOrTypeNames.Add(tn);
            foreach (var list in _globalProcedures.Values)
                foreach (var s in list)
                    if (!string.IsNullOrEmpty(s.OwnerClass)) _globalClassOrTypeNames.Add(s.OwnerClass);

            // Canonicalize derived-type CSharpType casing, cyclic class flags & c_ptr globally across all pre-scanned modules/signatures
            CanonicalizeAllPreScannedTypes();
            PrecomputeModuleConstFlags();
        }

        private void CanonicalizeAllPreScannedTypes()
        {
            foreach (var modList in _modulesByName.Values)
            {
                foreach (var mod in modList)
                {
                    foreach (var t in mod.Types.Values)
                    {
                        foreach (var f in t.Fields)
                        {
                            CanonicalizeDerivedFieldOrVar(f, mod, mod.SourceFilePath);
                            if (f.IsDerivedType && !f.IsArray && (f.IsAllocatable || f.IsPointer))
                                _scalarRefDerivedTypes.Add(f.CSharpType);
                        }
                    }
                    foreach (var v in mod.Vars.Values)
                    {
                        CanonicalizeDerivedFieldOrVar(v, mod, mod.SourceFilePath);
                        if (v.IsDerivedType && !v.IsArray && (v.IsAllocatable || v.IsPointer))
                            _scalarRefDerivedTypes.Add(v.CSharpType);
                    }
                    foreach (var sub in mod.Subroutines.Values) CanonicalizeSignatureTypes(sub, mod);
                    foreach (var abs in mod.AbstractInterfaces.Values) CanonicalizeSignatureTypes(abs, mod);
                }
            }
            foreach (var list in _globalProcedures.Values)
            {
                foreach (var sig in list) CanonicalizeSignatureTypes(sig, null);
            }
            foreach (var modList in _modulesByName.Values)
            {
                foreach (var mod in modList)
                {
                    foreach (var t in mod.Types.Values)
                    {
                        t.IsReferenceType = _scalarRefDerivedTypes.Contains(t.Name) || _scalarRefDerivedTypes.Contains(t.RawName ?? t.Name) || IsCyclicDerivedType(t, mod.Types, null);
                    }
                }
            }
        }

        private void PrecomputeModuleConstFlags()
        {
            var moduleList = new List<ModuleDefinition>();
            var modContexts = new Dictionary<ModuleDefinition, SymbolContext>();
            foreach (var list in _modulesByName.Values)
            {
                foreach (var mod in list)
                {
                    moduleList.Add(mod);
                    foreach (var v in mod.Vars.Values) v.IsEmitConst = false;
                }
            }
            foreach (var mod in moduleList)
            {
                modContexts[mod] = BuildLightweightModuleContext(mod);
            }

            for (int pass = 0; pass < 8; pass++)
            {
                bool changed = false;
                foreach (var mod in moduleList)
                {
                    SymbolContext ctx = modContexts[mod];
                    foreach (var v in mod.Vars.Values)
                    {
                        bool next = ComputeCanEmitConst(v, ctx);
                        if (next != v.IsEmitConst)
                        {
                            v.IsEmitConst = next;
                            changed = true;
                        }
                    }
                }
                if (!changed) break;
            }
        }

        private SymbolContext BuildLightweightModuleContext(ModuleDefinition mod)
        {
            var visibleVars = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            var visibleCommonVars = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            var visibleSubs = new Dictionary<string, SubroutineSignature>(StringComparer.OrdinalIgnoreCase);
            var visibleGenerics = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var visibleOperators = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var visibleTypes = new Dictionary<string, DerivedTypeInfo>(mod.Types, StringComparer.OrdinalIgnoreCase);
            var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var importedNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var importedTypeKeys = new HashSet<string>(mod.Types.Keys, StringComparer.OrdinalIgnoreCase);
            var visitedMods = new HashSet<ModuleDefinition> { mod };
            var dummyVarOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            var dummySubOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            var dummyTypeOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            var dummyGenericOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            var dummyAbstractIfaces = new Dictionary<string, SubroutineSignature>(StringComparer.OrdinalIgnoreCase);
            var dummyAbstractOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);

            foreach (string usedName in mod.UsedModules)
            {
                ModuleDefinition um = ResolveModuleDefinition(usedName, mod.SourceFilePath, null);
                ImportModuleSymbolsTransitive(
                    um, null, visibleVars, visibleSubs, visibleTypes, visibleGenerics, visibleOperators,
                    dummyVarOwners, dummySubOwners, dummyTypeOwners, dummyGenericOwners, dummyAbstractIfaces, dummyAbstractOwners,
                    importedTypeKeys, visitedMods, 1, mod.Name);
            }

            return new SymbolContext(
                mod.SourceFilePath,
                mod.NamespaceName,
                mod.CSharpClassName,
                mod.Name,
                mod.Vars,
                visibleVars,
                visibleCommonVars,
                visibleTypes,
                visibleSubs,
                visibleGenerics,
                aliases,
                importedNames,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))
            {
                IsModuleScope = true
            };
        }

        private bool ComputeCanEmitConst(VariableInfo v, SymbolContext ctx)
        {
            if (v == null || !v.IsConst || v.IsArray || v.IsDerivedType || v.IsComplex || string.IsNullOrEmpty(v.InitialValue))
                return false;

            if (v.CSharpType == "string")
            {
                ExprResult initRes = ParseExpr(v.InitialValue, ctx, "string");
                if ((v.CharLength > 0 || v.IsAssumedCharLength) && initRes.IsStringLiteral && initRes.RawStringValue != null)
                    return true;
                if (v.CharLength > 0 || (!v.IsAssumedCharLength && !string.IsNullOrEmpty(v.CharLengthExpr)))
                    return false;
                return IsConstantCSharpExpression(initRes.Code, ctx);
            }

            if (v.CSharpType == "int" || v.CSharpType == "double" || v.CSharpType == "float" || v.CSharpType == "bool")
            {
                ExprResult initRes = ParseExpr(v.InitialValue, ctx, v.CSharpType);
                string initCode = GetExprParser().CoerceScalarForAssignment(initRes, v.CSharpType);
                return IsConstantCSharpExpression(initCode, ctx);
            }

            return false;
        }

        private static readonly HashSet<string> ConstAllowedBuiltins = new HashSet<string>(StringComparer.Ordinal)
        {
            "true", "false", "int", "double", "float", "bool", "string", "char", "long", "short", "byte", "decimal",
            "Math.PI", "Math.E", "double.MaxValue", "double.MinValue", "int.MaxValue", "int.MinValue",
            "float.MaxValue", "float.MinValue", "short.MaxValue", "short.MinValue"
        };

        private bool IsConstantCSharpExpression(string code, SymbolContext ctx)
        {
            if (string.IsNullOrWhiteSpace(code)) return false;
            int i = 0;
            int n = code.Length;
            while (i < n)
            {
                char c = code[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '"')
                {
                    i++;
                    while (i < n)
                    {
                        if (code[i] == '\\' && i + 1 < n) { i += 2; continue; }
                        if (code[i] == '"') { i++; break; }
                        i++;
                    }
                    continue;
                }
                if (c == '\'')
                {
                    i++;
                    while (i < n)
                    {
                        if (code[i] == '\\' && i + 1 < n) { i += 2; continue; }
                        if (code[i] == '\'') { i++; break; }
                        i++;
                    }
                    continue;
                }
                if (c == '[' || c == ']') return false;
                if (c == ')')
                {
                    i++;
                    int k = i;
                    while (k < n && char.IsWhiteSpace(code[k])) k++;
                    if (k < n && code[k] == '.') return false;
                    continue;
                }
                if (char.IsDigit(c) || (c == '.' && i + 1 < n && char.IsDigit(code[i + 1])))
                {
                    while (i < n && (char.IsLetterOrDigit(code[i]) || code[i] == '.'))
                    {
                        if ((code[i] == 'e' || code[i] == 'E') && i + 1 < n && (code[i + 1] == '+' || code[i + 1] == '-'))
                        {
                            i += 2;
                            continue;
                        }
                        i++;
                    }
                    continue;
                }
                if (char.IsLetter(c) || c == '_' || c == '@')
                {
                    int start = i;
                    while (i < n)
                    {
                        while (i < n && (char.IsLetterOrDigit(code[i]) || code[i] == '_' || code[i] == '@')) i++;
                        if (i + 1 < n && code[i] == '.' && (char.IsLetter(code[i + 1]) || code[i + 1] == '_' || code[i + 1] == '@'))
                        {
                            i++;
                            continue;
                        }
                        break;
                    }
                    string ident = code.Substring(start, i - start);
                    int k = i;
                    while (k < n && char.IsWhiteSpace(code[k])) k++;
                    if (k < n && code[k] == '(') return false;
                    if (ConstAllowedBuiltins.Contains(ident)) continue;

                    VariableInfo resolved = ResolveConstVariableForCheck(ident, ctx);
                    if (resolved == null || !resolved.IsConst || !resolved.IsEmitConst) return false;
                    continue;
                }
                i++;
            }
            return true;
        }

        private VariableInfo ResolveConstVariableForCheck(string ident, SymbolContext ctx)
        {
            if (string.IsNullOrEmpty(ident) || ctx == null) return null;
            int dot = ident.LastIndexOf('.');
            if (dot > 0)
            {
                string modCls = ident.Substring(0, dot);
                string mem = ident.Substring(dot + 1);
                foreach (var list in _modulesByName.Values)
                {
                    foreach (var m in list)
                    {
                        if (string.Equals(m.CSharpClassName, modCls, StringComparison.OrdinalIgnoreCase))
                        {
                            VariableInfo mv;
                            if (m.Vars.TryGetValue(mem, out mv)) return mv;
                            foreach (var kv in m.Vars.Values)
                                if (string.Equals(kv.Name, mem, StringComparison.OrdinalIgnoreCase)) return kv;
                        }
                    }
                }
            }

            VariableInfo v = ctx.ResolveVar(ident);
            if (v != null) return v;
            string unesc = FortranIdentifierHelper.UnescapeIdentifier(ident);
            if (!string.Equals(unesc, ident, StringComparison.Ordinal))
            {
                v = ctx.ResolveVar(unesc);
                if (v != null) return v;
            }
            return null;
        }

        private bool IsCyclicDerivedType(DerivedTypeInfo root, Dictionary<string, DerivedTypeInfo> localTypes, SymbolContext ctx)
        {
            if (root == null) return false;
            var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root.Name };
            return HasTypeCycleFromFields(root, root.Name, localTypes, ctx, visiting, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }

        private bool HasTypeCycleFromFields(DerivedTypeInfo current, string targetName, Dictionary<string, DerivedTypeInfo> localTypes, SymbolContext ctx, HashSet<string> visiting, HashSet<string> visited)
        {
            if (current == null) return false;
            foreach (var f in current.Fields)
            {
                if (!f.IsDerivedType || f.IsArray) continue;
                string fType = f.CSharpType;
                if (string.IsNullOrEmpty(fType)) continue;
                if (string.Equals(fType, targetName, StringComparison.OrdinalIgnoreCase)) return true;

                DerivedTypeInfo next = null;
                if (localTypes != null && localTypes.TryGetValue(fType, out DerivedTypeInfo ld)) next = ld;
                else if (ctx != null) next = ctx.ResolveType(fType);
                if (next == null) next = ResolveDerivedTypeGlobal(fType, null, null);
                if (next == null || !visited.Add(next.Name)) continue;
                if (visiting.Add(next.Name))
                {
                    if (HasTypeCycleFromFields(next, targetName, localTypes, ctx, visiting, visited)) return true;
                    visiting.Remove(next.Name);
                }
            }
            return false;
        }

        private void CanonicalizeDerivedFieldOrVar(VariableInfo v, ModuleDefinition ownerMod, string callerFile)
        {
            if (v == null) return;
            if (string.Equals(v.CSharpType, "c_ptr", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(v.CSharpType, "c_funptr", StringComparison.OrdinalIgnoreCase))
            {
                v.CSharpType = "object";
                v.IsDerivedType = false;
                return;
            }
            if (!v.IsDerivedType) return;
            DerivedTypeInfo dt = ResolveDerivedTypeGlobal(v.CSharpType, ownerMod, callerFile);
            if (dt != null) v.CSharpType = dt.Name;
        }

        private void CanonicalizeSignatureTypes(SubroutineSignature sig, ModuleDefinition ownerMod)
        {
            if (sig == null) return;
            foreach (var p in sig.Parameters)
            {
                if (string.Equals(p.ElementType, "c_ptr", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.ElementType, "c_funptr", StringComparison.OrdinalIgnoreCase))
                {
                    p.ElementType = "object";
                    p.CSharpType = p.IsArray ? (p.Rank <= 1 ? "object[]" : "object[" + new string(',', p.Rank - 1) + "]") : "object";
                    continue;
                }

                DerivedTypeInfo dt = ResolveDerivedTypeForSig(p.ElementType, sig, ownerMod, out ModuleDefinition dtMod);
                if (dt != null)
                {
                    p.ElementType = dt.Name;
                    p.CSharpType = p.IsArray ? (p.Rank <= 1 ? dt.Name + "[]" : dt.Name + "[" + new string(',', p.Rank - 1) + "]") : dt.Name;
                    if (dtMod != null) { p.TypeOwnerModule = dtMod.Name; p.TypeOwnerNamespace = dtMod.NamespaceName; }
                    else { p.TypeOwnerModule = dt.OwnerModule; p.TypeOwnerNamespace = dt.OwnerNamespace; }
                }
            }
            if (sig.IsFunction && !string.IsNullOrEmpty(sig.ReturnElementType))
            {
                if (string.Equals(sig.ReturnElementType, "c_ptr", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(sig.ReturnElementType, "c_funptr", StringComparison.OrdinalIgnoreCase))
                {
                    sig.ReturnElementType = "object";
                    sig.ReturnType = sig.IsReturnArray ? (sig.ReturnRank <= 1 ? "object[]" : "object[" + new string(',', sig.ReturnRank - 1) + "]") : "object";
                }
                else
                {
                    DerivedTypeInfo rdt = ResolveDerivedTypeGlobal(sig.ReturnElementType, ownerMod, sig.SourceFilePath);
                    if (rdt != null)
                    {
                        sig.ReturnElementType = rdt.Name;
                        sig.ReturnType = sig.IsReturnArray ? (sig.ReturnRank <= 1 ? rdt.Name + "[]" : rdt.Name + "[" + new string(',', sig.ReturnRank - 1) + "]") : rdt.Name;
                    }
                }
            }
        }

        private DerivedTypeInfo ResolveDerivedTypeGlobal(string rawOrCsName, ModuleDefinition ownerMod, string callerFile)
        {
            if (string.IsNullOrEmpty(rawOrCsName)) return null;
            if (ownerMod != null && ownerMod.Types.TryGetValue(rawOrCsName, out DerivedTypeInfo localDt)) return localDt;
            List<DerivedTypeInfo> candidates;
            if (!_globalTypesByName.TryGetValue(rawOrCsName, out candidates) || candidates.Count == 0) return null;
            if (candidates.Count == 1) return candidates[0];

            // Prefer candidate from used modules, same module, same project, or same folder
            if (ownerMod != null)
            {
                foreach (string u in ownerMod.UsedModules)
                {
                    ModuleDefinition um = ResolveModuleDefinition(u, ownerMod.SourceFilePath, new[] { rawOrCsName });
                    if (um != null && um.Types.TryGetValue(rawOrCsName, out DerivedTypeInfo usedDt)) return usedDt;
                }
            }
            DerivedTypeInfo best = candidates[0];
            int bestScore = int.MinValue;
            string cDir = string.IsNullOrEmpty(callerFile) ? string.Empty : (Path.GetDirectoryName(callerFile) ?? string.Empty);
            foreach (var dt in candidates)
            {
                int score = 0;
                ModuleDefinition m = !string.IsNullOrEmpty(dt.OwnerModule) ? FindScannedModule(null, dt.OwnerModule) : null;
                if (!string.IsNullOrEmpty(callerFile) && m != null && !string.IsNullOrEmpty(m.SourceFilePath))
                {
                    if (_projectIndex.ShareProject(callerFile, m.SourceFilePath)) score += 1000;
                    if (string.Equals(cDir, Path.GetDirectoryName(m.SourceFilePath) ?? string.Empty, StringComparison.OrdinalIgnoreCase)) score += 300;
                }
                if (score > bestScore) { bestScore = score; best = dt; }
            }
            return best;
        }

        private static void EnsureModuleClassNameDoesNotCollideWithMembers(ModuleDefinition mod)
        {
            bool conflict = mod.Vars.Values.Any(v => string.Equals(v.Name, mod.CSharpClassName, StringComparison.Ordinal))
                         || mod.Subroutines.Values.Any(s => string.Equals(s.Name, mod.CSharpClassName, StringComparison.Ordinal))
                         || mod.Types.Values.Any(t => string.Equals(t.Name, mod.CSharpClassName, StringComparison.Ordinal));
            if (conflict)
            {
                mod.CSharpClassName = mod.CSharpClassName + "_Mod";
                foreach (var sub in mod.Subroutines.Values) sub.OwnerClass = mod.CSharpClassName;
            }
        }

        public string Convert(string fortranCode, string fallbackClassName, bool isFixedForm, bool emitHelpers = true)
        {
            return ConvertFile(null, fortranCode, fallbackClassName, isFixedForm, emitHelpers);
        }

        public string ConvertFile(string filePath, string fortranCode, string fallbackClassName, bool isFixedForm, bool emitHelpers = true)
        {
            _tempVarCounter = 0;
            _caseVarCounter = 0;
            _usesRuntimeHelpers = false;
            _usesFileIoHelpers = false;
            _exprParser = null;
            _emittedStubKeys.Clear();
            string normPath = string.IsNullOrEmpty(filePath) ? string.Empty : ProjectMembershipIndex.SafeFullPath(filePath);
            string sanitizedFallback = FortranIdentifierHelper.SanitizeTypeOrNamespaceName(fallbackClassName);

            List<string> defines = _projectIndex.GetDefinesForFile(normPath);
            List<string> statements = FortranPreprocessor.Preprocess(fortranCode, isFixedForm, filePath, defines, _projectIndex.ResolveIncludeFile);
            if (!_isBatchMode || !_batchFinalized)
            {
                PreScanUnits(statements, normPath, sanitizedFallback);
            }

            string fileNs = "ConvertedFortran";
            if (!string.IsNullOrEmpty(normPath) && _fileNamespaces.TryGetValue(normPath, out string mappedNs))
            {
                fileNs = mappedNs;
            }

            string resolvedProgramClassName = (!string.IsNullOrEmpty(normPath) && _fileFallbackClasses.TryGetValue(normPath, out string mappedClass))
                ? mappedClass
                : sanitizedFallback;
            string programNs = fileNs;

            var moduleBlocks = new List<Tuple<string, string>>();
            var mainClassBody = new StringBuilder();
            var pendingLeadingComments = new List<string>();
            bool mainClassHasContent = false;
            var extraImports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var standaloneEmittedStructs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int index = 0;
            bool insideImplicitMain = false;

            Action flushCommentsToMain = () =>
            {
                if (pendingLeadingComments.Count > 0)
                {
                    foreach (string cmt in pendingLeadingComments) mainClassBody.AppendLine("        " + cmt);
                    pendingLeadingComments.Clear();
                }
            };

            while (index < statements.Count)
            {
                string line = statements[index];
                if (string.IsNullOrWhiteSpace(line)) { index++; continue; }
                if (line.StartsWith("//"))
                {
                    if (mainClassHasContent) mainClassBody.AppendLine("        " + line);
                    else pendingLeadingComments.Add(line);
                    index++;
                    continue;
                }

                Match modMatch = ModuleStartRegex.Match(line);
                if (modMatch.Success && !IsModuleProcedureLine(line))
                {
                    int endIdx = FindBlockEnd(statements, index, "MODULE");
                    string modRawName = modMatch.Groups[1].Value;
                    ModuleDefinition modDef = FindScannedModule(normPath, modRawName);
                    string modNs = (modDef != null && !string.IsNullOrEmpty(modDef.NamespaceName)) ? modDef.NamespaceName : fileNs;
                    var modSb = new StringBuilder();
                    EmitModule(modSb, modRawName, modDef, statements.GetRange(index + 1, endIdx - index - 1), normPath, extraImports, pendingLeadingComments);
                    pendingLeadingComments.Clear();
                    moduleBlocks.Add(Tuple.Create(modNs, modSb.ToString()));
                    index = endIdx + 1;
                    continue;
                }

                Match progMatch = ProgramStartRegex.Match(line);
                if (progMatch.Success)
                {
                    flushCommentsToMain();
                    mainClassHasContent = true;
                    if (string.IsNullOrEmpty(normPath) || !_fileProgramNames.ContainsKey(normPath))
                    {
                        string pCls = FortranIdentifierHelper.SanitizeTypeOrNamespaceName(progMatch.Groups[1].Value);
                        if (!string.Equals(pCls, "Main", StringComparison.Ordinal)) resolvedProgramClassName = pCls;
                    }
                    int endIdx = FindBlockEnd(statements, index, "PROGRAM");
                    EmitProgramUnit(mainClassBody, resolvedProgramClassName, programNs, statements.GetRange(index + 1, endIdx - index - 1), normPath, extraImports, standaloneEmittedStructs);
                    index = endIdx + 1;
                    continue;
                }

                if (TryParseSubroutineHeader(line, out string topSubName, out _))
                {
                    flushCommentsToMain();
                    mainClassHasContent = true;
                    if (string.Equals(FortranIdentifierHelper.SanitizeIdentifier(topSubName), resolvedProgramClassName, StringComparison.Ordinal))
                        resolvedProgramClassName = resolvedProgramClassName + "_Unit";
                    int endIdx = FindBlockEnd(statements, index, "SUBROUTINE");
                    EmitSubroutine(mainClassBody, line, statements.GetRange(index + 1, endIdx - index - 1), null, programNs, resolvedProgramClassName, normPath, false, extraImports, null, standaloneEmittedStructs);
                    index = endIdx + 1;
                    continue;
                }

                if (TryParseFunctionHeader(line, out _, out _, out string topFnName, out _, out _))
                {
                    flushCommentsToMain();
                    mainClassHasContent = true;
                    if (string.Equals(FortranIdentifierHelper.SanitizeIdentifier(topFnName), resolvedProgramClassName, StringComparison.Ordinal))
                        resolvedProgramClassName = resolvedProgramClassName + "_Unit";
                    int endIdx = FindBlockEnd(statements, index, "FUNCTION");
                    EmitFunction(mainClassBody, line, statements.GetRange(index + 1, endIdx - index - 1), null, programNs, resolvedProgramClassName, normPath, false, extraImports, null, standaloneEmittedStructs);
                    index = endIdx + 1;
                    continue;
                }

                if (Regex.IsMatch(line, @"^END(?:\s*(?:PROGRAM|MODULE|SUBROUTINE|FUNCTION)(?:\s+\w+)?)?$", RegexOptions.IgnoreCase))
                {
                    index++;
                    continue;
                }

                if (!insideImplicitMain)
                {
                    flushCommentsToMain();
                    mainClassHasContent = true;
                    int endIdx = statements.Count;
                    for (int j = index; j < statements.Count; j++)
                    {
                        string sj = statements[j];
                        if ((ModuleStartRegex.IsMatch(sj) && !IsModuleProcedureLine(sj)) ||
                            ProgramStartRegex.IsMatch(sj) ||
                            TryParseSubroutineHeader(sj, out _, out _) ||
                            TryParseFunctionHeader(sj, out _, out _, out _, out _, out _))
                        {
                            endIdx = j;
                            break;
                        }
                    }
                    EmitProgramUnit(mainClassBody, resolvedProgramClassName, programNs, statements.GetRange(index, endIdx - index), normPath, extraImports, standaloneEmittedStructs);
                    insideImplicitMain = true;
                    index = endIdx;
                    continue;
                }
                index++;
            }

            // Collect USEd modules from file (resolved to exact namespaces, including transitive public dependencies)
            HashSet<string> usedStaticDirectives = BuildUsingStaticDirectives(statements, normPath, extraImports);

            var sb = new StringBuilder();
            if (emitHelpers && _usesRuntimeHelpers) _usesFileIoHelpers = true;
            sb.AppendLine("using System;");
            if (_usesFileIoHelpers)
            {
                sb.AppendLine("using System.Collections.Generic;");
                sb.AppendLine("using System.Globalization;");
                sb.AppendLine("using System.IO;");
                sb.AppendLine("using System.Text;");
                sb.AppendLine("using System.Text.RegularExpressions;");
            }
            if (_usesRuntimeHelpers) sb.AppendLine("using static ConvertedFortran.FortranRuntime;");
            if (_usesFileIoHelpers) sb.AppendLine("using static ConvertedFortran.FortranFileIO;");
            foreach (string directive in usedStaticDirectives.OrderBy(d => d, StringComparer.Ordinal))
            {
                sb.AppendLine(directive);
            }

            // Emit grouped namespace blocks so multi-module files always keep each module in its exact assigned namespace
            var nsGroups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var nsOrder = new List<string>();
            Action<string, string> addToNs = (nsKey, bodyText) =>
            {
                if (string.IsNullOrEmpty(bodyText)) return;
                List<string> list;
                if (!nsGroups.TryGetValue(nsKey, out list))
                {
                    list = new List<string>();
                    nsGroups[nsKey] = list;
                    nsOrder.Add(nsKey);
                }
                list.Add(bodyText);
            };

            if (emitHelpers && _usesRuntimeHelpers) addToNs("ConvertedFortran", FortranHelperTemplates.RuntimeClassCode);
            if (emitHelpers && _usesFileIoHelpers) addToNs("ConvertedFortran", FortranHelperTemplates.FileIoClassCode);
            if (emitHelpers && _commonBlocks.Count > 0) addToNs("ConvertedFortran", BuildCommonBlocksBody(4));
            foreach (var mb in moduleBlocks) addToNs(mb.Item1, mb.Item2);
            if (mainClassHasContent && mainClassBody.Length > 0)
            {
                var mcSb = new StringBuilder();
                mcSb.AppendLine("    public static class " + resolvedProgramClassName);
                mcSb.AppendLine("    {");
                mcSb.Append(mainClassBody);
                mcSb.AppendLine("    }");
                addToNs(programNs, mcSb.ToString());
            }

            if (nsOrder.Count == 0 && pendingLeadingComments.Count > 0)
            {
                foreach (string cmt in pendingLeadingComments) sb.AppendLine(cmt);
            }

            foreach (string nsKey in nsOrder)
            {
                sb.AppendLine();
                sb.AppendLine("namespace " + nsKey);
                sb.AppendLine("{");
                foreach (string block in nsGroups[nsKey]) sb.Append(block);
                sb.AppendLine("}");
            }
            return sb.ToString();
        }

        public string BuildSharedCommonBlocksFile()
        {
            if (_commonBlocks.Count == 0) return string.Empty;
            _usesRuntimeHelpers = false;
            string body = BuildCommonBlocksBody(4);
            var sb = new StringBuilder();
            sb.AppendLine("using System;");
            if (_usesRuntimeHelpers) sb.AppendLine("using static ConvertedFortran.FortranRuntime;");
            sb.AppendLine();
            sb.AppendLine("namespace ConvertedFortran");
            sb.AppendLine("{");
            sb.Append(body);
            sb.AppendLine("}");
            return sb.ToString();
        }

        private string BuildCommonBlocksBody(int indentSpaces)
        {
            var sb = new StringBuilder();
            var emptyCtx = CreateEmptyContext();
            foreach (CommonBlockInfo cb in _commonBlocks.Values)
            {
                string ind = new string(' ', indentSpaces);
                sb.AppendLine(ind + "public static class " + cb.ClassName);
                sb.AppendLine(ind + "{");
                foreach (VariableInfo v in cb.OrderedVariables)
                {
                    EmitVariableDeclaration(sb, (indentSpaces / 4) + 1, v, emptyCtx, true);
                }
                sb.AppendLine(ind + "}");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private HashSet<string> BuildUsingStaticDirectives(List<string> statements, string callerFilePath, HashSet<string> extraImports)
        {
            var directives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool usedPortLib = false;

            var modOnlyMap = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in statements)
            {
                Match m = UseRegex.Match(raw.Trim());
                if (!m.Success) continue;
                string modName = m.Groups[1].Value;
                if (BuiltInSystemModules.Contains(modName))
                {
                    if (!string.Equals(modName, "iso_c_binding", StringComparison.OrdinalIgnoreCase) || !RewriteInteropPointers)
                        usedPortLib = true;
                    continue;
                }

                HashSet<string> syms;
                if (!modOnlyMap.TryGetValue(modName, out syms))
                {
                    syms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    modOnlyMap[modName] = syms;
                }
                if (m.Groups[2].Success)
                {
                    foreach (string s in ExtractUseSymbols(m.Groups[2].Value)) syms.Add(s);
                }
            }

            if (usedPortLib)
            {
                _usesRuntimeHelpers = true;
                directives.Add("using static ConvertedFortran.FortranPortLib;");
            }

            foreach (var kvp in modOnlyMap)
            {
                ModuleDefinition target = ResolveModuleDefinition(kvp.Key, callerFilePath, kvp.Value);
                if (target != null && !_ambiguousModuleClasses.Contains(target.CSharpClassName))
                {
                    directives.Add("using static " + target.NamespaceName + "." + target.CSharpClassName + ";");
                }
            }

            foreach (string extra in extraImports)
            {
                directives.Add(extra);
            }

            return directives;
        }

        private void AddModuleAndTransitiveUsings(ModuleDefinition mod, HashSet<string> directives, HashSet<ModuleDefinition> visited, int depth, string callerFilePath = null)
        {
            if (mod == null || depth > 4 || !visited.Add(mod)) return;
            directives.Add("using static " + mod.NamespaceName + "." + mod.CSharpClassName + ";");
            foreach (string usedName in mod.UsedModules)
            {
                ModuleDefinition usedMod = ResolveModuleDefinition(usedName, callerFilePath ?? mod.SourceFilePath, null);
                AddModuleAndTransitiveUsings(usedMod, directives, visited, depth + 1, callerFilePath);
            }
        }

        private bool HasSymbolTransitive(ModuleDefinition mod, string sym, int depth, HashSet<ModuleDefinition> visited)
        {
            if (mod == null || depth > 4 || !visited.Add(mod)) return false;
            if (mod.Vars.ContainsKey(sym) || mod.Subroutines.ContainsKey(sym) || mod.Types.ContainsKey(sym) || mod.GenericInterfaces.ContainsKey(sym))
                return true;
            foreach (string usedName in mod.UsedModules)
            {
                ModuleDefinition usedMod = ResolveModuleDefinition(usedName, mod.SourceFilePath, null);
                if (HasSymbolTransitive(usedMod, sym, depth + 1, visited)) return true;
            }
            return false;
        }

        private ModuleDefinition FindScannedModule(string sourcePath, string modName)
        {
            if (!string.IsNullOrEmpty(sourcePath))
            {
                string key = sourcePath + "::" + modName;
                ModuleDefinition exact;
                if (_modulesByFileAndName.TryGetValue(key, out exact)) return exact;
            }
            List<ModuleDefinition> list;
            if (_modulesByName.TryGetValue(modName, out list) && list.Count > 0) return list[0];
            return null;
        }

        private ModuleDefinition ResolveModuleDefinition(string modName, string callerFilePath, IEnumerable<string> requestedSymbols)
        {
            List<ModuleDefinition> candidates;
            if (!_modulesByName.TryGetValue(modName, out candidates) || candidates.Count == 0) return null;
            if (candidates.Count == 1) return candidates[0];

            string callerDir = string.IsNullOrEmpty(callerFilePath) ? string.Empty : (Path.GetDirectoryName(callerFilePath) ?? string.Empty);
            var reqList = requestedSymbols != null ? requestedSymbols.ToList() : new List<string>();

            ModuleDefinition best = candidates[0];
            int bestScore = int.MinValue;
            foreach (ModuleDefinition c in candidates)
            {
                int score = 0;
                if (!string.IsNullOrEmpty(callerFilePath) && !string.IsNullOrEmpty(c.SourceFilePath))
                {
                    if (string.Equals(callerFilePath, c.SourceFilePath, StringComparison.OrdinalIgnoreCase)) score += 2000;
                    if (_projectIndex.ShareProject(callerFilePath, c.SourceFilePath)) score += 1000;
                    string cDir = Path.GetDirectoryName(c.SourceFilePath) ?? string.Empty;
                    if (string.Equals(callerDir, cDir, StringComparison.OrdinalIgnoreCase)) score += 300;
                    if (c.SourceFilePath.IndexOf(Path.DirectorySeparatorChar + "Shared" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0) score += 50;
                }
                foreach (string sym in reqList)
                {
                    if (HasSymbolTransitive(c, sym, 0, new HashSet<ModuleDefinition>()))
                        score += 80;
                }
                if (score > bestScore) { bestScore = score; best = c; }
            }
            return best;
        }

        private SubroutineSignature ResolveGlobalOrImportedSubroutine(string procName, SymbolContext ctx)
        {
            return ResolveGlobalOrImportedSubroutine(procName, ctx, -1, null);
        }

        private SubroutineSignature ResolveGlobalOrImportedSubroutine(string procName, SymbolContext ctx, int argCount, bool? preferFunction)
        {
            List<SubroutineSignature> list;
            if (!_globalProcedures.TryGetValue(procName, out list) || list.Count == 0) return null;
            if (list.Count == 1) return list[0];

            string callerFile = ctx != null ? ctx.SourceFilePath : null;
            string callerDir = string.IsNullOrEmpty(callerFile) ? string.Empty : (Path.GetDirectoryName(callerFile) ?? string.Empty);

            SubroutineSignature best = list[0];
            int bestScore = int.MinValue;
            foreach (var s in list)
            {
                int score = 0;
                if (!string.IsNullOrEmpty(callerFile) && !string.IsNullOrEmpty(s.SourceFilePath))
                {
                    if (string.Equals(callerFile, s.SourceFilePath, StringComparison.OrdinalIgnoreCase)) score += 2000;
                    if (_projectIndex.ShareProject(callerFile, s.SourceFilePath)) score += 1000;
                    string sDir = Path.GetDirectoryName(s.SourceFilePath) ?? string.Empty;
                    if (string.Equals(callerDir, sDir, StringComparison.OrdinalIgnoreCase)) score += 300;
                    if (s.SourceFilePath.IndexOf(Path.DirectorySeparatorChar + "Shared" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0) score += 50;
                }
                if (preferFunction.HasValue && s.IsFunction == preferFunction.Value) score += 1500;
                if (argCount >= 0)
                {
                    int minArgs = s.Parameters.Count(p => !p.IsOptional);
                    int maxArgs = s.Parameters.Count;
                    if (argCount >= minArgs && argCount <= maxArgs)
                    {
                        score += 1200;
                        if (argCount == maxArgs) score += 200;
                    }
                    else
                    {
                        score -= 2000;
                    }
                }
                if (score > bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        private void RegisterEntrySignatures(
            List<string> body,
            List<string> bodyNoTypes,
            string ownerModule,
            string ownerNamespace,
            string ownerClass,
            string sourceFilePath,
            ModuleDefinition targetMod,
            bool isEnclosingFunction = false,
            string fallbackRetType = null)
        {
            foreach (string raw in body)
            {
                Match em = EntryStmtRegex.Match(raw.Trim());
                if (!em.Success) continue;
                string entryName = em.Groups[1].Value.Trim();
                string entryParams = em.Groups[2].Success ? em.Groups[2].Value.Trim() : string.Empty;
                SubroutineSignature eSig;
                if (isEnclosingFunction)
                {
                    eSig = ParseFunctionSignature("FUNCTION " + entryName + "(" + entryParams + ")", bodyNoTypes, ownerModule, ownerNamespace, ownerClass, sourceFilePath);
                }
                else
                {
                    eSig = ParseSubroutineSignature("SUBROUTINE " + entryName + "(" + entryParams + ")", bodyNoTypes, ownerModule, ownerNamespace, ownerClass, sourceFilePath);
                }
                if (targetMod != null) targetMod.Subroutines[eSig.RawName ?? eSig.Name] = eSig;
                else RegisterGlobalProcedure(eSig);
            }
        }

        private void PreScanUnits(List<string> statements, string sourceFilePath, string fallbackClassName)
        {
            int index = 0;
            while (index < statements.Count)
            {
                string line = statements[index].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//")) { index++; continue; }

                Match modMatch = ModuleStartRegex.Match(line);
                if (modMatch.Success && !IsModuleProcedureLine(line))
                {
                    int endIdx = FindBlockEnd(statements, index, "MODULE");
                    PreScanModule(modMatch.Groups[1].Value, statements.GetRange(index + 1, endIdx - index - 1), sourceFilePath);
                    index = endIdx + 1;
                    continue;
                }

                if (TryParseSubroutineHeader(line, out _, out _))
                {
                    int endIdx = FindBlockEnd(statements, index, "SUBROUTINE");
                    List<string> rawBody = statements.GetRange(index + 1, endIdx - index - 1);
                    SplitInternalContains(rawBody, out List<string> mainBody, out _);
                    var tmpTypes = new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
                    List<string> bodyNoTypes = PreScanDerivedTypesOnly(mainBody, null, tmpTypes);
                    SubroutineSignature sig = ParseSubroutineSignature(line, bodyNoTypes, null, "ConvertedFortran", fallbackClassName, sourceFilePath);
                    RegisterGlobalProcedure(sig);
                    RegisterEntrySignatures(mainBody, bodyNoTypes, null, "ConvertedFortran", fallbackClassName, sourceFilePath, null);
                    index = endIdx + 1;
                    continue;
                }

                if (TryParseFunctionHeader(line, out _, out _, out _, out _, out _))
                {
                    int endIdx = FindBlockEnd(statements, index, "FUNCTION");
                    List<string> rawBody = statements.GetRange(index + 1, endIdx - index - 1);
                    SplitInternalContains(rawBody, out List<string> mainBody, out _);
                    var tmpTypes = new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
                    List<string> bodyNoTypes = PreScanDerivedTypesOnly(mainBody, null, tmpTypes);
                    SubroutineSignature sig = ParseFunctionSignature(line, bodyNoTypes, null, "ConvertedFortran", fallbackClassName, sourceFilePath);
                    RegisterGlobalProcedure(sig);
                    RegisterEntrySignatures(mainBody, bodyNoTypes, null, "ConvertedFortran", fallbackClassName, sourceFilePath, null, true, sig.ReturnElementType);
                    index = endIdx + 1;
                    continue;
                }

                if (ProgramStartRegex.IsMatch(line))
                {
                    int endIdx = FindBlockEnd(statements, index, "PROGRAM");
                    var tmpTypes = new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
                    PreScanDerivedTypesOnly(statements.GetRange(index + 1, endIdx - index - 1), null, tmpTypes);
                    index = endIdx + 1;
                    continue;
                }

                index++;
            }
        }

        private void RegisterGlobalProcedure(SubroutineSignature sig)
        {
            List<SubroutineSignature> list;
            if (!_globalProcedures.TryGetValue(sig.RawName ?? sig.Name, out list))
            {
                list = new List<SubroutineSignature>();
                _globalProcedures[sig.RawName ?? sig.Name] = list;
            }
            // Replace if same source file + name already scanned
            int existing = list.FindIndex(s =>
                string.Equals(s.SourceFilePath ?? string.Empty, sig.SourceFilePath ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(s.Name, sig.Name, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0) list[existing] = sig;
            else list.Add(sig);
        }

        private void PreScanModule(string rawModuleName, List<string> body, string sourceFilePath)
        {
            string modCsName = FortranIdentifierHelper.SanitizeTypeOrNamespaceName(rawModuleName);
            var mod = new ModuleDefinition
            {
                Name = rawModuleName,
                CSharpClassName = modCsName,
                NamespaceName = "ConvertedFortran",
                SourceFilePath = sourceFilePath
            };

            int containsIdx = FindTopLevelContainsIndex(body);
            List<string> specLines = containsIdx >= 0 ? body.GetRange(0, containsIdx) : body;
            List<string> procLines = containsIdx >= 0 ? body.GetRange(containsIdx + 1, body.Count - containsIdx - 1) : new List<string>();

            List<string> remainingSpecs = PreScanDerivedTypesOnly(specLines, rawModuleName, mod.Types);
            foreach (string rawSpec in specLines)
            {
                Match um = UseRegex.Match(rawSpec.Trim());
                if (um.Success && !BuiltInSystemModules.Contains(um.Groups[1].Value) && !mod.UsedModules.Contains(um.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
                    mod.UsedModules.Add(um.Groups[1].Value);
            }
            ScanInterfaceBlocks(remainingSpecs, mod.GenericInterfaces, mod.GenericOperators, mod.AbstractInterfaces, mod.ExternalInterfaces, sourceFilePath, rawModuleName, modCsName);
            List<string> cleanSpecs = StripInterfaceBlocks(remainingSpecs);

            var modSpecCtx = new SymbolContext(sourceFilePath, "ConvertedFortran", modCsName, rawModuleName, null, null, null, mod.Types, null, null, null, null, null)
            {
                IsModuleScope = true
            };
            var specDecls = ScanSpecifications(cleanSpecs, modSpecCtx, null, true);
            foreach (var kvp in specDecls)
            {
                if (mod.ExternalInterfaces.ContainsKey(kvp.Key)) kvp.Value.IsExternal = true;
                mod.Vars[kvp.Key] = kvp.Value;
            }
            foreach (var extKvp in mod.ExternalInterfaces)
            {
                if (!mod.Subroutines.ContainsKey(extKvp.Key))
                    mod.Subroutines[extKvp.Key] = extKvp.Value;
            }

            int idx = 0;
            while (idx < procLines.Count)
            {
                string line = procLines[idx].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//")) { idx++; continue; }

                if (TryParseSubroutineHeader(line, out _, out _))
                {
                    int endIdx = FindBlockEnd(procLines, idx, "SUBROUTINE");
                    List<string> rawSubBody = procLines.GetRange(idx + 1, endIdx - idx - 1);
                    SplitInternalContains(rawSubBody, out List<string> mainSubBody, out _);
                    List<string> subBody = PreScanDerivedTypesOnly(mainSubBody, rawModuleName, mod.Types);
                    SubroutineSignature sig = ParseSubroutineSignature(line, subBody, rawModuleName, mod.NamespaceName, modCsName, sourceFilePath);
                    mod.Subroutines[sig.RawName ?? sig.Name] = sig;
                    RegisterEntrySignatures(mainSubBody, subBody, rawModuleName, mod.NamespaceName, modCsName, sourceFilePath, mod);
                    idx = endIdx + 1;
                    continue;
                }

                if (TryParseFunctionHeader(line, out _, out _, out _, out _, out _))
                {
                    int endIdx = FindBlockEnd(procLines, idx, "FUNCTION");
                    List<string> rawFnBody = procLines.GetRange(idx + 1, endIdx - idx - 1);
                    SplitInternalContains(rawFnBody, out List<string> mainFnBody, out _);
                    List<string> fnBody = PreScanDerivedTypesOnly(mainFnBody, rawModuleName, mod.Types);
                    SubroutineSignature sig = ParseFunctionSignature(line, fnBody, rawModuleName, mod.NamespaceName, modCsName, sourceFilePath);
                    mod.Subroutines[sig.RawName ?? sig.Name] = sig;
                    RegisterEntrySignatures(mainFnBody, fnBody, rawModuleName, mod.NamespaceName, modCsName, sourceFilePath, mod, true, sig.ReturnElementType);
                    idx = endIdx + 1;
                    continue;
                }
                idx++;
            }

            List<ModuleDefinition> modList;
            if (!_modulesByName.TryGetValue(rawModuleName, out modList))
            {
                modList = new List<ModuleDefinition>();
                _modulesByName[rawModuleName] = modList;
            }
            int existingIdx = modList.FindIndex(m => string.Equals(m.SourceFilePath ?? string.Empty, sourceFilePath ?? string.Empty, StringComparison.OrdinalIgnoreCase));
            if (existingIdx >= 0) modList[existingIdx] = mod;
            else modList.Add(mod);

            if (!string.IsNullOrEmpty(sourceFilePath))
            {
                _modulesByFileAndName[sourceFilePath + "::" + rawModuleName] = mod;
            }
        }

        private List<string> PreScanDerivedTypesOnly(List<string> lines, string ownerModule, Dictionary<string, DerivedTypeInfo> targetMap)
        {
            var leftover = new List<string>();
            int i = 0;
            while (i < lines.Count)
            {
                string line = lines[i].Trim();
                if (TryParseTypeStart(line, out string typeName, out string baseType))
                {
                    int endIdx = FindBlockEnd(lines, i, "TYPE");
                    var typeInfo = new DerivedTypeInfo
                    {
                        RawName = typeName,
                        Name = FortranIdentifierHelper.SanitizeTypeOrNamespaceName(typeName),
                        OwnerModule = ownerModule,
                        BaseTypeName = baseType
                    };
                    bool inContains = false;
                    foreach (string fl in lines.GetRange(i + 1, endIdx - i - 1))
                    {
                        string ft = fl.Trim();
                        if (string.IsNullOrEmpty(ft) || ft.StartsWith("//")) continue;
                        if (Regex.IsMatch(ft, @"^CONTAINS$", RegexOptions.IgnoreCase)) { inContains = true; continue; }
                        if (inContains)
                        {
                            Match tbpM = Regex.Match(ft, @"^PROCEDURE(?:\s*\([^)]*\))?(?:\s*,\s*(?:PASS(?:\([^)]*\))?|NOPASS|DEFERRED|NON_OVERRIDABLE|PUBLIC|PRIVATE))*\s*(?:::|\s)\s*([A-Za-z_][A-Za-z0-9_$]*)(?:\s*=>\s*([A-Za-z_][A-Za-z0-9_$]*))?$", RegexOptions.IgnoreCase);
                            if (tbpM.Success)
                            {
                                string bindName = tbpM.Groups[1].Value.Trim();
                                string tgtName = (tbpM.Groups[2].Success && !string.IsNullOrWhiteSpace(tbpM.Groups[2].Value)) ? tbpM.Groups[2].Value.Trim() : bindName;
                                typeInfo.TypeBoundProcedures[bindName] = tgtName;
                            }
                            continue;
                        }
                        if (Regex.IsMatch(ft, @"^(PRIVATE|PUBLIC|SEQUENCE|UNION|END\s*UNION|MAP|END\s*MAP)$", RegexOptions.IgnoreCase))
                            continue;
                        if (TryParseDeclaration(ft, out List<VariableInfo> parsedFields))
                        {
                            foreach (var pf in parsedFields)
                            {
                                // Prevent CS0542 field name matching enclosing struct name
                                if (string.Equals(pf.Name, typeInfo.Name, StringComparison.Ordinal))
                                    pf.Name = pf.Name + "_Field";
                                if (pf.IsDerivedType && !pf.IsArray && (pf.IsAllocatable || pf.IsPointer))
                                    _scalarRefDerivedTypes.Add(pf.CSharpType);
                                typeInfo.Fields.Add(pf);
                            }
                        }
                    }
                    targetMap[typeName] = typeInfo;
                    RegisterGlobalType(typeInfo);
                    i = endIdx + 1;
                    continue;
                }
                leftover.Add(lines[i]);
                i++;
            }
            return leftover;
        }

        private void RegisterGlobalType(DerivedTypeInfo t)
        {
            List<DerivedTypeInfo> list;
            if (!_globalTypesByName.TryGetValue(t.RawName ?? t.Name, out list))
            {
                list = new List<DerivedTypeInfo>();
                _globalTypesByName[t.RawName ?? t.Name] = list;
            }
            if (!list.Any(x => string.Equals(x.OwnerModule ?? string.Empty, t.OwnerModule ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                               string.Equals(x.Name, t.Name, StringComparison.OrdinalIgnoreCase)))
                list.Add(t);
        }

        private void ScanInterfaceBlocks(
            List<string> lines,
            Dictionary<string, List<string>> genericInterfaces,
            Dictionary<string, string> genericOperators,
            Dictionary<string, SubroutineSignature> abstractInterfaces,
            Dictionary<string, SubroutineSignature> externalInterfaces,
            string sourceFilePath,
            string ownerModule,
            string ownerClass)
        {
            int i = 0;
            while (i < lines.Count)
            {
                string line = lines[i].Trim();
                Match opM = Regex.Match(line, @"^(?:ABSTRACT\s+)?INTERFACE\s+OPERATOR\s*\(\s*([^)]+)\s*\)", RegexOptions.IgnoreCase);
                if (opM.Success)
                {
                    int endIdx = FindBlockEnd(lines, i, "INTERFACE");
                    string rawOp = opM.Groups[1].Value.Trim();
                    bool isSymOp = rawOp == "+" || rawOp == "-" || rawOp == "*" || rawOp == "/" || rawOp == "**" || rawOp == "//" ||
                                   rawOp == "==" || rawOp == "/=" || rawOp == "<" || rawOp == "<=" || rawOp == ">" || rawOp == ">=";
                    string normOp = isSymOp ? rawOp : (rawOp.StartsWith(".") && rawOp.EndsWith(".") ? rawOp : ("." + rawOp.Trim('.') + "."));
                    for (int k = i + 1; k < endIdx; k++)
                    {
                        string kl = lines[k].Trim();
                        Match mp = Regex.Match(kl, @"^MODULE\s+PROCEDURE(?:\s*::|\s+)\s*(.+)$", RegexOptions.IgnoreCase);
                        if (mp.Success)
                        {
                            foreach (string p in FortranExpressionParser.SplitTopLevel(mp.Groups[1].Value, ','))
                            {
                                string pt = p.Trim();
                                if (!string.IsNullOrEmpty(pt) && !genericOperators.ContainsKey(normOp))
                                {
                                    genericOperators[normOp] = pt;
                                    break;
                                }
                            }
                        }
                        else if (TryParseFunctionHeader(kl, out _, out _, out string fnName, out _, out _))
                        {
                            if (!string.IsNullOrEmpty(fnName) && !genericOperators.ContainsKey(normOp))
                                genericOperators[normOp] = fnName;
                        }
                    }
                    i = endIdx + 1;
                    continue;
                }

                bool isAbstract = Regex.IsMatch(line, @"^ABSTRACT\s+INTERFACE\b", RegexOptions.IgnoreCase);
                Match m = Regex.Match(line, @"^(?:ABSTRACT\s+)?INTERFACE(?:\s+([A-Za-z_][A-Za-z0-9_$]*))?", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    int endIdx = FindBlockEnd(lines, i, "INTERFACE");
                    string genName = m.Groups[1].Success ? m.Groups[1].Value : null;
                    if (!string.IsNullOrEmpty(genName))
                    {
                        if (!genericInterfaces.TryGetValue(genName, out List<string> procs))
                        {
                            procs = new List<string>();
                            genericInterfaces[genName] = procs;
                        }
                        for (int k = i + 1; k < endIdx; k++)
                        {
                            Match mp = Regex.Match(lines[k].Trim(), @"^MODULE\s+PROCEDURE(?:\s*::|\s+)\s*(.+)$", RegexOptions.IgnoreCase);
                            if (mp.Success)
                            {
                                foreach (string p in FortranExpressionParser.SplitTopLevel(mp.Groups[1].Value, ','))
                                {
                                    string pt = p.Trim();
                                    if (!string.IsNullOrEmpty(pt)) procs.Add(pt);
                                }
                            }
                        }
                    }
                    else
                    {
                        int k = i + 1;
                        while (k < endIdx)
                        {
                            string kl = lines[k].Trim();
                            if (TryParseSubroutineHeader(kl, out string sName, out _))
                            {
                                int sEnd = FindBlockEnd(lines, k, "SUBROUTINE");
                                if (sEnd > endIdx) sEnd = endIdx;
                                SubroutineSignature sSig = ParseSubroutineSignature(kl, lines.GetRange(k + 1, sEnd - k - 1), ownerModule, "ConvertedFortran", ownerClass, sourceFilePath);
                                if (isAbstract && abstractInterfaces != null) abstractInterfaces[sName] = sSig;
                                else if (!isAbstract && externalInterfaces != null) externalInterfaces[sName] = sSig;
                                k = sEnd + 1;
                                continue;
                            }
                            if (TryParseFunctionHeader(kl, out _, out _, out string fName, out _, out _))
                            {
                                int fEnd = FindBlockEnd(lines, k, "FUNCTION");
                                if (fEnd > endIdx) fEnd = endIdx;
                                SubroutineSignature fSig = ParseFunctionSignature(kl, lines.GetRange(k + 1, fEnd - k - 1), ownerModule, "ConvertedFortran", ownerClass, sourceFilePath);
                                if (isAbstract && abstractInterfaces != null) abstractInterfaces[fName] = fSig;
                                else if (!isAbstract && externalInterfaces != null) externalInterfaces[fName] = fSig;
                                k = fEnd + 1;
                                continue;
                            }
                            k++;
                        }
                    }
                    i = endIdx + 1;
                    continue;
                }
                i++;
            }
        }

        private List<string> StripInterfaceBlocks(List<string> lines)
        {
            var result = new List<string>();
            int i = 0;
            while (i < lines.Count)
            {
                string line = lines[i].Trim();
                if (Regex.IsMatch(line, @"^(?:ABSTRACT\s+)?INTERFACE\b", RegexOptions.IgnoreCase))
                {
                    int endIdx = FindBlockEnd(lines, i, "INTERFACE");
                    result.Add("// INTERFACE block omitted");
                    i = endIdx + 1;
                    continue;
                }
                result.Add(lines[i]);
                i++;
            }
            return result;
        }

        private Dictionary<string, VariableInfo> ScanSpecifications(List<string> lines, SymbolContext ctxForCommon, HashSet<string> paramNames = null, bool isModuleScope = false)
        {
            var dict = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            var paramPending = new List<Tuple<string, bool>>();
            var dimPending = new List<string>();
            var attrPending = new List<Tuple<string, string>>();
            var commonPending = new List<string>();
            var crayPointees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool defaultPrivate = false;
            var explicitPublic = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var explicitPrivate = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int li = 0; li < lines.Count; li++)
            {
                string line = lines[li].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//")) continue;

                if (isModuleScope)
                {
                    if (Regex.IsMatch(line, @"^PRIVATE$", RegexOptions.IgnoreCase)) { defaultPrivate = true; continue; }
                    if (Regex.IsMatch(line, @"^PUBLIC$", RegexOptions.IgnoreCase)) { defaultPrivate = false; continue; }
                    Match visM = Regex.Match(line, @"^(PUBLIC|PRIVATE)(?:\s*::|\s+(?!\s*[=(%]))(.+)$", RegexOptions.IgnoreCase);
                    if (visM.Success)
                    {
                        bool isPrivList = string.Equals(visM.Groups[1].Value, "PRIVATE", StringComparison.OrdinalIgnoreCase);
                        foreach (string rawSym in FortranExpressionParser.SplitTopLevel(visM.Groups[2].Value, ','))
                        {
                            string sym = rawSym.Trim();
                            if (Regex.IsMatch(sym, @"^[A-Za-z_][A-Za-z0-9_$]*$"))
                            {
                                if (isPrivList) explicitPrivate.Add(sym);
                                else explicitPublic.Add(sym);
                            }
                        }
                        continue;
                    }
                }

                // Anonymous INTERFACE declaring dummy procedure parameters (e.g., subroutine Procs())
                if (Regex.IsMatch(line, @"^(?:ABSTRACT\s+)?INTERFACE\b", RegexOptions.IgnoreCase))
                {
                    int endIf = FindBlockEnd(lines, li, "INTERFACE");
                    bool isNamedOrOp = Regex.IsMatch(line, @"^INTERFACE\s+(?:OPERATOR|[A-Za-z_][A-Za-z0-9_$]*)", RegexOptions.IgnoreCase) ||
                                       Regex.IsMatch(line, @"^ABSTRACT\s+INTERFACE\b", RegexOptions.IgnoreCase);
                    if (!isNamedOrOp)
                    {
                        int k = li + 1;
                        while (k < endIf)
                        {
                            string kl = lines[k].Trim();
                            if (TryParseSubroutineHeader(kl, out string sName, out _))
                            {
                                int sEnd = FindBlockEnd(lines, k, "SUBROUTINE");
                                if (sEnd > endIf) sEnd = endIf;
                                SubroutineSignature sSig = ParseSubroutineSignature(kl, lines.GetRange(k + 1, sEnd - k - 1), null, "ConvertedFortran", null, null);
                                if (paramNames != null && paramNames.Contains(sName))
                                {
                                    string delType = sSig.Parameters.Count > 0
                                        ? ("Action<" + string.Join(", ", sSig.Parameters.Select(p => p.CSharpType)) + ">")
                                        : "Action";
                                    dict[sName] = new VariableInfo
                                    {
                                        RawName = sName,
                                        Name = FortranIdentifierHelper.SanitizeIdentifier(sName),
                                        CSharpType = delType,
                                        IsExternal = true,
                                        IsProcedurePointer = true
                                    };
                                }
                                else if (ctxForCommon != null && !ctxForCommon.VisibleSubroutines.ContainsKey(sName))
                                {
                                    SubroutineSignature realSig = ResolveGlobalOrImportedSubroutine(sName, ctxForCommon, sSig.Parameters.Count, false);
                                    if (realSig != null) ctxForCommon.VisibleSubroutines[sName] = realSig;
                                    else { ctxForCommon.VisibleSubroutines[sName] = sSig; ctxForCommon.UnresolvedInterfaceProcs.Add(sSig); }
                                }
                                k = sEnd + 1;
                                continue;
                            }
                            if (TryParseFunctionHeader(kl, out _, out _, out string fName, out _, out _))
                            {
                                int fEnd = FindBlockEnd(lines, k, "FUNCTION");
                                if (fEnd > endIf) fEnd = endIf;
                                SubroutineSignature fSig = ParseFunctionSignature(kl, lines.GetRange(k + 1, fEnd - k - 1), null, "ConvertedFortran", null, null);
                                if (paramNames != null && paramNames.Contains(fName))
                                {
                                    string funcType = fSig.Parameters.All(p => string.IsNullOrEmpty(p.Modifier))
                                        ? ("Func<" + string.Join(", ", fSig.Parameters.Select(p => p.CSharpType).Concat(new[] { fSig.ReturnType })) + ">")
                                        : "Action";
                                    dict[fName] = new VariableInfo
                                    {
                                        RawName = fName,
                                        Name = FortranIdentifierHelper.SanitizeIdentifier(fName),
                                        CSharpType = funcType,
                                        IsExternal = true,
                                        IsProcedurePointer = true
                                    };
                                }
                                else if (ctxForCommon != null && !ctxForCommon.VisibleSubroutines.ContainsKey(fName))
                                {
                                    SubroutineSignature realSig = ResolveGlobalOrImportedSubroutine(fName, ctxForCommon, fSig.Parameters.Count, true);
                                    if (realSig != null) ctxForCommon.VisibleSubroutines[fName] = realSig;
                                    else { ctxForCommon.VisibleSubroutines[fName] = fSig; ctxForCommon.UnresolvedInterfaceProcs.Add(fSig); }
                                }
                                k = fEnd + 1;
                                continue;
                            }
                            k++;
                        }
                    }
                    li = endIf;
                    continue;
                }

                Match crayPtrMatch = Regex.Match(line, @"^POINTER\s*\(\s*([A-Za-z_$][A-Za-z0-9_$]*)\s*,\s*([A-Za-z_$][A-Za-z0-9_$]*)\s*\)$", RegexOptions.IgnoreCase);
                if (crayPtrMatch.Success)
                {
                    string ptrRaw = crayPtrMatch.Groups[1].Value.Trim();
                    string pointeeRaw = crayPtrMatch.Groups[2].Value.Trim();
                    crayPointees.Add(pointeeRaw);
                    ctxForCommon?.CrayPointerProcs.Add(pointeeRaw);
                    if (!dict.ContainsKey(ptrRaw))
                    {
                        dict[ptrRaw] = new VariableInfo
                        {
                            RawName = ptrRaw,
                            Name = FortranIdentifierHelper.SanitizeIdentifier(ptrRaw),
                            CSharpType = "long"
                        };
                    }
                    continue;
                }

                if (Regex.IsMatch(line, @"^IMPLICIT\s+NONE$", RegexOptions.IgnoreCase))
                {
                    if (ctxForCommon != null) ctxForCommon.HasImplicitNone = true;
                    continue;
                }

                Match impMatch = ImplicitStmtRegex.Match(line);
                if (impMatch.Success && ctxForCommon != null)
                {
                    ParseImplicitStatement(impMatch.Groups[1].Value, ctxForCommon);
                    continue;
                }

                bool isTopLevelAssign = FortranExpressionParser.FindAssignmentEquals(line) > 0;

                Match paramMatch = ParameterStmtRegex.Match(line);
                if (paramMatch.Success)
                {
                    bool isParenless = !paramMatch.Groups[1].Success;
                    paramPending.Add(Tuple.Create(paramMatch.Groups[1].Success ? paramMatch.Groups[1].Value : paramMatch.Groups[2].Value, isParenless));
                    continue;
                }

                if (!isTopLevelAssign)
                {
                    Match dimMatch = DimensionStmtRegex.Match(line);
                    if (dimMatch.Success) { dimPending.Add(dimMatch.Groups[1].Value); continue; }

                    Match commonMatch = CommonStmtRegex.Match(line);
                    if (commonMatch.Success) { commonPending.Add(line); continue; }

                    Match attrMatch = StandaloneAttrRegex.Match(line);
                    if (attrMatch.Success)
                    {
                        attrPending.Add(Tuple.Create(attrMatch.Groups[1].Value, attrMatch.Groups[2].Value));
                        continue;
                    }
                }

                if (TryParseDeclaration(line, out List<VariableInfo> vars))
                {
                    foreach (var v in vars)
                    {
                        string key = v.RawName ?? v.Name;
                        if (dict.TryGetValue(key, out VariableInfo existing))
                        {
                            MergeVariableInfo(existing, v, ctxForCommon != null && ctxForCommon.IsModuleScope);
                        }
                        else
                        {
                            dict[key] = v;
                        }
                    }
                }
            }

            // Apply standalone DIMENSION
            foreach (string dimClause in dimPending)
            {
                foreach (string rawItem in FortranExpressionParser.SplitTopLevel(dimClause, ','))
                {
                    string item = rawItem.Trim();
                    int openIdx = item.IndexOf('(');
                    int closeIdx = openIdx > 0 ? FortranExpressionParser.FindMatchingParen(item, openIdx) : -1;
                    if (openIdx <= 0 || closeIdx <= openIdx) continue;
                    string rawName = item.Substring(0, openIdx).Trim();
                    if (!Regex.IsMatch(rawName, @"^[A-Za-z_][A-Za-z0-9_$]*$")) continue;
                    string bounds = item.Substring(openIdx + 1, closeIdx - openIdx - 1).Trim();
                    var dims = FortranExpressionParser.ParseArrayDimensions(bounds);
                    if (dict.TryGetValue(rawName, out VariableInfo v))
                    {
                        v.IsArray = true;
                        v.Dimensions = dims;
                    }
                    else
                    {
                        string impType = ctxForCommon != null ? ctxForCommon.ResolveImplicitCSharpType(rawName, MapRealToFloat) : ResolveDefaultImplicitType(rawName);
                        dict[rawName] = new VariableInfo
                        {
                            RawName = rawName,
                            Name = FortranIdentifierHelper.SanitizeIdentifier(rawName),
                            CSharpType = impType,
                            IsArray = true,
                            Dimensions = dims
                        };
                    }
                }
            }

            // Apply standalone PARAMETER (...) or parentless PARAMETER x = val
            foreach (var paramEntry in paramPending)
            {
                string paramClause = paramEntry.Item1;
                bool isParenless = paramEntry.Item2;
                foreach (string rawAssign in FortranExpressionParser.SplitTopLevel(paramClause, ','))
                {
                    int eq = FortranExpressionParser.FindAssignmentEquals(rawAssign);
                    if (eq <= 0) continue;
                    string rawName = rawAssign.Substring(0, eq).Trim();
                    if (!Regex.IsMatch(rawName, @"^[A-Za-z_][A-Za-z0-9_$]*$")) continue;
                    string val = rawAssign.Substring(eq + 1).Trim();
                    if (dict.TryGetValue(rawName, out VariableInfo v))
                    {
                        v.IsConst = true;
                        v.InitialValue = val;
                    }
                    else
                    {
                        string impType = ctxForCommon != null ? ctxForCommon.ResolveImplicitCSharpType(rawName, MapRealToFloat) : ResolveDefaultImplicitType(rawName);
                        if (isParenless)
                        {
                            if (Regex.IsMatch(val, @"^[+-]?\d+$")) impType = "int";
                            else if (Regex.IsMatch(val, @"^\.(?:TRUE|FALSE)\.$", RegexOptions.IgnoreCase)) impType = "bool";
                            else if (val.StartsWith("'") || val.StartsWith("\"")) impType = "string";
                            else if (Regex.IsMatch(val, @"^[+-]?(?:\d+\.\d*|\.\d+|\d+(?:[ED][+-]?\d+))$", RegexOptions.IgnoreCase)) impType = MapRealToFloat ? "float" : "double";
                        }
                        dict[rawName] = new VariableInfo
                        {
                            RawName = rawName,
                            Name = FortranIdentifierHelper.SanitizeIdentifier(rawName),
                            CSharpType = impType,
                            IsConst = true,
                            InitialValue = val
                        };
                    }
                }
            }

            // Apply standalone attributes (SAVE, INTENT, OPTIONAL, ALLOCATABLE, EXTERNAL, etc.)
            foreach (var pair in attrPending)
            {
                string attrUpper = pair.Item1.Trim().ToUpperInvariant();
                foreach (string rawItem in FortranExpressionParser.SplitTopLevel(pair.Item2, ','))
                {
                    string item = rawItem.Trim();
                    if (string.IsNullOrEmpty(item)) continue;
                    string rawName = item;
                    List<ArrayDimension> dims = null;
                    int openIdx = item.IndexOf('(');
                    int closeIdx = openIdx > 0 ? FortranExpressionParser.FindMatchingParen(item, openIdx) : -1;
                    if (openIdx > 0 && closeIdx > openIdx)
                    {
                        rawName = item.Substring(0, openIdx).Trim();
                        dims = FortranExpressionParser.ParseArrayDimensions(item.Substring(openIdx + 1, closeIdx - openIdx - 1));
                    }
                    if (!Regex.IsMatch(rawName, @"^[A-Za-z_][A-Za-z0-9_$]*$")) continue;
                    if (!dict.TryGetValue(rawName, out VariableInfo v))
                    {
                        if (attrUpper == "PUBLIC" || attrUpper == "PRIVATE" || attrUpper == "EXTERNAL" || attrUpper == "INTRINSIC")
                            continue;
                        string impType = ctxForCommon != null ? ctxForCommon.ResolveImplicitCSharpType(rawName, MapRealToFloat) : ResolveDefaultImplicitType(rawName);
                        v = new VariableInfo
                        {
                            RawName = rawName,
                            Name = FortranIdentifierHelper.SanitizeIdentifier(rawName),
                            CSharpType = impType
                        };
                        dict[rawName] = v;
                    }
                    if (attrUpper == "ALLOCATABLE") { v.IsAllocatable = true; if (dims != null) { v.IsArray = true; v.Dimensions = dims; } }
                    else if (attrUpper == "OPTIONAL") v.IsOptional = true;
                    else if (attrUpper == "SAVE") v.IsSave = true;
                    else if (attrUpper == "POINTER") v.IsPointer = true;
                    else if (attrUpper == "TARGET") v.IsTarget = true;
                    else if (attrUpper == "EXTERNAL") v.IsExternal = true;
                    else if (attrUpper == "PUBLIC") v.IsPublic = true;
                    else if (attrUpper == "PRIVATE") v.IsPrivate = true;
                    else if (attrUpper.StartsWith("INTENT"))
                    {
                        Match im = Regex.Match(attrUpper, @"INTENT\s*\(\s*(INOUT|IN|OUT)\s*\)");
                        if (im.Success) v.Intent = im.Groups[1].Value;
                    }
                }
            }

            // Apply COMMON /block/ vars
            foreach (string cline in commonPending)
            {
                Match cm = CommonStmtRegex.Match(cline);
                if (!cm.Success) continue;
                string blockName = cm.Groups[1].Success && !string.IsNullOrWhiteSpace(cm.Groups[1].Value)
                    ? cm.Groups[1].Value.Trim()
                    : "_Blank";
                string commonClass = "Common_" + FortranIdentifierHelper.SanitizeTypeOrNamespaceName(blockName);
                if (!_commonBlocks.TryGetValue(blockName, out CommonBlockInfo cb))
                {
                    cb = new CommonBlockInfo { BlockName = blockName, ClassName = commonClass, NamespaceName = "ConvertedFortran" };
                    _commonBlocks[blockName] = cb;
                }
                else
                {
                    commonClass = cb.ClassName;
                }
                foreach (string rawItem in FortranExpressionParser.SplitTopLevel(cm.Groups[2].Value, ','))
                {
                    string item = rawItem.Trim();
                    if (string.IsNullOrEmpty(item)) continue;
                    string rawName = item;
                    List<ArrayDimension> dims = null;
                    int openIdx = item.IndexOf('(');
                    int closeIdx = openIdx > 0 ? FortranExpressionParser.FindMatchingParen(item, openIdx) : -1;
                    if (openIdx > 0 && closeIdx > openIdx)
                    {
                        rawName = item.Substring(0, openIdx).Trim();
                        dims = FortranExpressionParser.ParseArrayDimensions(item.Substring(openIdx + 1, closeIdx - openIdx - 1));
                    }
                    if (!Regex.IsMatch(rawName, @"^[A-Za-z_][A-Za-z0-9_$]*$")) continue;
                    if (!dict.TryGetValue(rawName, out VariableInfo v))
                    {
                        string impType = ctxForCommon != null ? ctxForCommon.ResolveImplicitCSharpType(rawName, MapRealToFloat) : ResolveDefaultImplicitType(rawName);
                        v = new VariableInfo
                        {
                            RawName = rawName,
                            Name = FortranIdentifierHelper.SanitizeIdentifier(rawName),
                            CSharpType = impType
                        };
                        dict[rawName] = v;
                    }
                    if (dims != null) { v.IsArray = true; v.Dimensions = dims; }
                    v.IsCommon = true;
                    v.CommonClassName = commonClass;
                    if (!cb.Variables.ContainsKey(rawName))
                    {
                        cb.Variables[rawName] = v;
                        cb.OrderedVariables.Add(v);
                    }
                }
            }

            foreach (string pt in crayPointees)
            {
                if (dict.TryGetValue(pt, out VariableInfo pv) && !pv.IsArray && pv.CSharpType != "string")
                {
                    string pat = @"\bCALL\s+" + Regex.Escape(pt) + @"\b|(?<![A-Za-z0-9_$%])\b" + Regex.Escape(pt) + @"\s*\([^:=]*\)(?!\s*=)";
                    bool usedAsCall = lines.Any(l => !TryParseDeclaration(l.Trim(), out _) && Regex.IsMatch(l, pat, RegexOptions.IgnoreCase));
                    if (usedAsCall)
                    {
                        pv.IsExternal = true;
                        ctxForCommon?.CrayPointerProcs.Add(pt);
                    }
                }
            }

            // Only infer delegates on parameters in ParseSubroutineSignature / ParseFunctionSignature (never on local external declarations)
            foreach (var dv in dict.Values)
            {
                if (dv.IsDerivedType && !dv.IsArray && (dv.IsAllocatable || dv.IsPointer) && !string.IsNullOrEmpty(dv.CSharpType))
                {
                    _scalarRefDerivedTypes.Add(dv.CSharpType);
                }
            }

            if (isModuleScope)
            {
                foreach (var dv in dict.Values)
                {
                    string rk = dv.RawName ?? dv.Name;
                    if (explicitPrivate.Contains(rk) || explicitPrivate.Contains(dv.Name)) dv.IsPrivate = true;
                    else if (explicitPublic.Contains(rk) || explicitPublic.Contains(dv.Name)) dv.IsPrivate = false;
                    else if (defaultPrivate && !dv.IsPublic) dv.IsPrivate = true;
                }
            }

            return dict;
        }

        private void InferExternalDelegateSignature(VariableInfo extVar, List<string> lines, Dictionary<string, VariableInfo> dict, SymbolContext ctx)
        {
            string rawName = extVar.RawName ?? extVar.Name;
            string retType = !string.IsNullOrEmpty(extVar.CSharpType) ? extVar.CSharpType : "double";
            Regex callPat = new Regex(@"\bCALL\s+" + Regex.Escape(rawName) + @"\s*(?:\(([^)]*)\))?", RegexOptions.IgnoreCase);
            Regex exprPat = new Regex(@"(?<![A-Za-z0-9_$%.])\b" + Regex.Escape(rawName) + @"\s*\(([^)]*)\)", RegexOptions.IgnoreCase);

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//") || TryParseDeclaration(line, out _)) continue;
                Match cm = callPat.Match(line);
                if (cm.Success)
                {
                    var argTypes = InferDelegateArgTypes(cm.Groups[1].Success ? cm.Groups[1].Value : string.Empty, dict, ctx);
                    extVar.IsProcedurePointer = true;
                    extVar.CSharpType = argTypes.Count == 0 ? "Action" : ("Action<" + string.Join(", ", argTypes) + ">");
                    return;
                }
                Match em = exprPat.Match(line);
                if (em.Success)
                {
                    var argTypes = InferDelegateArgTypes(em.Groups[1].Value, dict, ctx);
                    extVar.IsProcedurePointer = true;
                    extVar.CSharpType = argTypes.Count == 0 ? ("Func<" + retType + ">") : ("Func<" + string.Join(", ", argTypes) + ", " + retType + ">");
                    return;
                }
            }
        }

        private List<string> InferDelegateArgTypes(string argsText, Dictionary<string, VariableInfo> dict, SymbolContext ctx)
        {
            var types = new List<string>();
            if (string.IsNullOrWhiteSpace(argsText)) return types;
            foreach (string rawArg in FortranExpressionParser.SplitTopLevel(argsText, ','))
            {
                string t = rawArg.Trim();
                if (string.IsNullOrEmpty(t)) continue;
                if (dict != null && dict.TryGetValue(t, out VariableInfo av))
                    types.Add(av.GetCSharpTypeName());
                else if (Regex.IsMatch(t, @"^[+-]?\d+$"))
                    types.Add("int");
                else if (t.StartsWith("'") || t.StartsWith("\""))
                    types.Add("string");
                else if (Regex.IsMatch(t, @"^\.(?:TRUE|FALSE)\.$", RegexOptions.IgnoreCase))
                    types.Add("bool");
                else
                    types.Add(ctx != null ? ctx.ResolveExpressionElementType(t) : ResolveDefaultImplicitType(t));
            }
            return types;
        }

        private void ParseImplicitStatement(string clause, SymbolContext ctx)
        {
            foreach (string rawPart in FortranExpressionParser.SplitTopLevel(clause, ','))
            {
                Match m = Regex.Match(rawPart.Trim(), @"^(INTEGER|REAL|DOUBLE\s*PRECISION|LOGICAL|CHARACTER|COMPLEX|DOUBLE\s*COMPLEX)\s*(?:\([^)]*\)|\*\d+)?\s*\(([^)]+)\)$", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string csType = MapFortranType(m.Groups[1].Value, null);
                foreach (string rng in FortranExpressionParser.SplitTopLevel(m.Groups[2].Value, ','))
                {
                    string r = rng.Trim().ToUpperInvariant();
                    if (r.Length == 1 && char.IsLetter(r[0]))
                    {
                        ctx.ImplicitRules.Add(new ImplicitRule { StartChar = r[0], EndChar = r[0], CSharpType = csType });
                    }
                    else if (r.Length >= 3 && r.Contains("-"))
                    {
                        string[] ab = r.Split('-');
                        if (ab.Length == 2 && ab[0].Trim().Length > 0 && ab[1].Trim().Length > 0)
                            ctx.ImplicitRules.Add(new ImplicitRule { StartChar = ab[0].Trim()[0], EndChar = ab[1].Trim()[0], CSharpType = csType });
                    }
                }
            }
        }

        private static void MergeVariableInfo(VariableInfo target, VariableInfo src, bool allowDualRank = false)
        {
            if (allowDualRank && target.IsArray && src.IsArray &&
                target.Rank != src.Rank &&
                ((target.Rank == 1 && src.Rank == 2) || (target.Rank == 2 && src.Rank == 1)) &&
                string.Equals(target.CSharpType, src.CSharpType, StringComparison.Ordinal))
            {
                target.IsDualRank = true;
                if (target.Rank == 1)
                {
                    target.AltDimensions = src.Dimensions;
                }
                else
                {
                    target.AltDimensions = target.Dimensions;
                    target.Dimensions = src.Dimensions;
                }
            }
            else if (src.IsArray)
            {
                target.IsArray = true;
                target.Dimensions = src.Dimensions;
            }
            if (src.IsAllocatable) target.IsAllocatable = true;
            if (src.IsConst) target.IsConst = true;
            if (src.IsOptional) target.IsOptional = true;
            if (src.IsSave) target.IsSave = true;
            if (src.IsPointer) target.IsPointer = true;
            if (src.IsTarget) target.IsTarget = true;
            if (src.IsExternal) target.IsExternal = true;
            if (src.IsProcedurePointer) { target.IsProcedurePointer = true; target.ProcedureInterfaceName = src.ProcedureInterfaceName; }
            if (!string.IsNullOrEmpty(src.Intent)) target.Intent = src.Intent;
            if (!string.IsNullOrEmpty(src.InitialValue)) target.InitialValue = src.InitialValue;
            if (src.CharLength > 0) target.CharLength = src.CharLength;
            if (!string.IsNullOrEmpty(src.CharLengthExpr)) target.CharLengthExpr = src.CharLengthExpr;
            if (src.IsAssumedCharLength) target.IsAssumedCharLength = true;
        }

        private Dictionary<string, string> ScanFormatLabels(List<string> lines)
        {
            var formats = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in lines)
            {
                Match lm = NumericLabelRegex.Match(raw.Trim());
                if (!lm.Success) continue;
                Match fm = FormatStmtRegex.Match(lm.Groups[2].Value.Trim());
                if (fm.Success) formats[lm.Groups[1].Value] = fm.Groups[1].Value.Trim();
            }
            return formats;
        }

        private Dictionary<string, VariableInfo> BuildInteropPointerMap(List<string> body, Dictionary<string, VariableInfo> declared)
        {
            var map = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            if (!RewriteInteropPointers) return map;

            foreach (string raw in body)
            {
                Match m = CallRegex.Match(raw.Trim());
                if (!m.Success || !string.Equals(m.Groups[1].Value, "c_f_pointer", StringComparison.OrdinalIgnoreCase)) continue;
                var args = FortranExpressionParser.SplitTopLevel(m.Groups[2].Value, ',').Select(a => a.Trim()).ToList();
                if (args.Count < 2) continue;

                if (declared.TryGetValue(args[0], out VariableInfo ptrInfo) &&
                    string.Equals(ptrInfo.CSharpType, "c_ptr", StringComparison.OrdinalIgnoreCase) &&
                    declared.TryGetValue(args[1], out VariableInfo targetInfo))
                {
                    map[ptrInfo.RawName ?? ptrInfo.Name] = targetInfo;
                }
            }
            return map;
        }

        private SubroutineSignature ParseSubroutineSignature(
            string header,
            List<string> body,
            string ownerModule,
            string ownerNamespace,
            string ownerClass,
            string sourceFilePath)
        {
            TryParseSubroutineHeader(header, out string rawName, out List<string> paramNames);
            string csName = FortranIdentifierHelper.SanitizeIdentifier(rawName);
            Dictionary<string, VariableInfo> declared = ScanSpecifications(body, null, new HashSet<string>(paramNames, StringComparer.OrdinalIgnoreCase));
            Dictionary<string, VariableInfo> interopMap = BuildInteropPointerMap(body, declared);

            var sig = new SubroutineSignature
            {
                RawName = rawName,
                Name = csName,
                OwnerModule = ownerModule,
                OwnerNamespace = ownerNamespace,
                OwnerClass = ownerClass,
                SourceFilePath = sourceFilePath,
                IsFunction = false
            };

            foreach (string p in paramNames)
            {
                if (p == "*") continue;
                if (interopMap.TryGetValue(p, out VariableInfo boundTarget))
                {
                    sig.Parameters.Add(new SubroutineParameter
                    {
                        RawName = boundTarget.RawName ?? boundTarget.Name,
                        Name = boundTarget.Name,
                        CSharpType = boundTarget.GetCSharpTypeName(),
                        ElementType = boundTarget.CSharpType,
                        Modifier = string.Empty,
                        IsArray = boundTarget.IsArray,
                        Rank = boundTarget.Rank,
                        CharLength = boundTarget.CharLength
                    });
                    continue;
                }

                if (declared.TryGetValue(p, out VariableInfo info))
                {
                    if (info.IsExternal && !info.IsProcedurePointer && !info.IsArray)
                        InferExternalDelegateSignature(info, body, declared, null);
                    sig.Parameters.Add(new SubroutineParameter
                    {
                        RawName = info.RawName ?? info.Name,
                        Name = info.Name,
                        CSharpType = info.GetCSharpTypeName(),
                        ElementType = info.CSharpType,
                        Modifier = (info.IsExternal || info.IsProcedurePointer) ? string.Empty : info.GetPassModifier(),
                        IsArray = info.IsArray,
                        Rank = info.Rank,
                        IsOptional = info.IsOptional,
                        IsExternalProc = info.IsExternal || info.IsProcedurePointer,
                        IsAllocatableOrPointer = info.IsAllocatable || info.IsPointer,
                        Intent = info.Intent,
                        CharLength = info.CharLength
                    });
                }
                else
                {
                    string impType = ResolveDefaultImplicitType(p);
                    sig.Parameters.Add(new SubroutineParameter
                    {
                        RawName = p,
                        Name = FortranIdentifierHelper.SanitizeIdentifier(p),
                        CSharpType = impType,
                        ElementType = impType,
                        Modifier = "ref",
                        IsArray = false
                    });
                }
            }

            foreach (string rawLine in body)
            {
                Match um = UseRegex.Match(rawLine.Trim());
                if (um.Success && !BuiltInSystemModules.Contains(um.Groups[1].Value) && !sig.UsedModules.Contains(um.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
                    sig.UsedModules.Add(um.Groups[1].Value);
            }

            return sig;
        }

        private SubroutineSignature ParseFunctionSignature(
            string header,
            List<string> body,
            string ownerModule,
            string ownerNamespace,
            string ownerClass,
            string sourceFilePath)
        {
            TryParseFunctionHeader(header, out string baseType, out string kindSpec, out string rawName, out List<string> paramNames, out string resultVar);
            string csName = FortranIdentifierHelper.SanitizeIdentifier(rawName);
            Dictionary<string, VariableInfo> declared = ScanSpecifications(body, null, new HashSet<string>(paramNames, StringComparer.OrdinalIgnoreCase));

            string returnElemType = !string.IsNullOrEmpty(baseType) ? MapFortranType(baseType, kindSpec) : null;
            string returnType = returnElemType;
            bool isRetArray = false;
            int retRank = 0;

            if (declared.TryGetValue(resultVar, out VariableInfo resDecl))
            {
                returnElemType = resDecl.CSharpType;
                returnType = resDecl.GetCSharpTypeName();
                isRetArray = resDecl.IsArray;
                retRank = resDecl.Rank;
            }
            if (string.IsNullOrEmpty(returnType))
            {
                returnElemType = ResolveDefaultImplicitType(rawName);
                returnType = returnElemType;
            }

            var sig = new SubroutineSignature
            {
                RawName = rawName,
                Name = csName,
                OwnerModule = ownerModule,
                OwnerNamespace = ownerNamespace,
                OwnerClass = ownerClass,
                SourceFilePath = sourceFilePath,
                IsFunction = true,
                ReturnType = returnType,
                ReturnElementType = returnElemType,
                IsReturnArray = isRetArray,
                ReturnRank = retRank
            };

            // Determine which function parameters without explicit INTENT are never mutated in body (safe to pass by value!)
            HashSet<string> mutatedVars = DetectMutatedVariablesInBody(body);

            foreach (string p in paramNames)
            {
                if (declared.TryGetValue(p, out VariableInfo info))
                {
                    if (info.IsExternal && !info.IsProcedurePointer && !info.IsArray)
                        InferExternalDelegateSignature(info, body, declared, null);
                    string modifier = (info.IsExternal || info.IsProcedurePointer) ? string.Empty : info.GetPassModifier();
                    if (string.IsNullOrEmpty(info.Intent) && !info.IsArray && !info.IsAllocatable && !info.IsPointer && !info.IsExternal && !info.IsProcedurePointer && !mutatedVars.Contains(p))
                    {
                        modifier = string.Empty;
                    }
                    sig.Parameters.Add(new SubroutineParameter
                    {
                        RawName = info.RawName ?? info.Name,
                        Name = info.Name,
                        CSharpType = info.GetCSharpTypeName(),
                        ElementType = info.CSharpType,
                        Modifier = modifier,
                        IsArray = info.IsArray,
                        Rank = info.Rank,
                        IsOptional = info.IsOptional,
                        IsExternalProc = info.IsExternal || info.IsProcedurePointer,
                        IsAllocatableOrPointer = info.IsAllocatable || info.IsPointer,
                        Intent = info.Intent,
                        CharLength = info.CharLength
                    });
                }
                else
                {
                    string impType = ResolveDefaultImplicitType(p);
                    sig.Parameters.Add(new SubroutineParameter
                    {
                        RawName = p,
                        Name = FortranIdentifierHelper.SanitizeIdentifier(p),
                        CSharpType = impType,
                        ElementType = impType,
                        Modifier = mutatedVars.Contains(p) ? "ref" : string.Empty,
                        IsArray = false
                    });
                }
            }

            foreach (string rawLine in body)
            {
                Match um = UseRegex.Match(rawLine.Trim());
                if (um.Success && !BuiltInSystemModules.Contains(um.Groups[1].Value) && !sig.UsedModules.Contains(um.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
                    sig.UsedModules.Add(um.Groups[1].Value);
            }

            return sig;
        }

        private static HashSet<string> DetectMutatedVariablesInBody(List<string> body)
        {
            var mutated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in body)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//")) continue;
                int eq = FortranExpressionParser.FindAssignmentEquals(line);
                if (eq > 0)
                {
                    string lhs = line.Substring(0, eq).Trim();
                    Match id = Regex.Match(lhs, @"^([A-Za-z_][A-Za-z0-9_$]*)");
                    if (id.Success) mutated.Add(id.Groups[1].Value);
                }
                if (TryParseCallStatement(line, out _, out string callArgsText) && !string.IsNullOrEmpty(callArgsText))
                {
                    foreach (string a in FortranExpressionParser.SplitTopLevel(callArgsText, ','))
                    {
                        Match id = Regex.Match(a.Trim(), @"^([A-Za-z_][A-Za-z0-9_$]*)$");
                        if (id.Success) mutated.Add(id.Groups[1].Value);
                    }
                }
            }
            return mutated;
        }

        private string ResolveDefaultImplicitType(string name)
        {
            if (!string.IsNullOrEmpty(name))
            {
                char c = char.ToUpperInvariant(name[0]);
                if (c >= 'I' && c <= 'N') return "int";
            }
            return MapRealToFloat ? "float" : "double";
        }

        private SymbolContext BuildContext(
            string sourceFilePath,
            string currentNamespace,
            string currentClass,
            string currentModule,
            List<string> unitLines,
            Dictionary<string, VariableInfo> localVars,
            SymbolContext parentContext = null)
        {
            var visibleVars = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            var visibleCommonVars = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            var visibleSubs = new Dictionary<string, SubroutineSignature>(StringComparer.OrdinalIgnoreCase);
            var visibleGenerics = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var visibleOperators = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var visibleTypes = new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
            var visibleVarOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            var visibleSubOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            var visibleTypeOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            var visibleGenericOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            var visibleAbstractIfaces = new Dictionary<string, SubroutineSignature>(StringComparer.OrdinalIgnoreCase);
            var visibleAbstractOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var importedNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var importedTypeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visitedMods = new HashSet<ModuleDefinition>();
            var explicitOnlyVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var explicitOnlySubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Seed common variables if declared locally
            foreach (var kvp in localVars)
            {
                if (kvp.Value.IsCommon) visibleCommonVars[kvp.Key] = kvp.Value;
            }

            // Process USE statements in unitLines
            foreach (string rawLine in unitLines)
            {
                Match m = UseRegex.Match(rawLine.Trim());
                if (!m.Success) continue;

                string modName = m.Groups[1].Value;
                if (BuiltInSystemModules.Contains(modName)) continue;

                HashSet<string> onlyFilter = null;
                var requested = new List<string>();
                if (m.Groups[2].Success && !string.IsNullOrWhiteSpace(m.Groups[2].Value))
                {
                    string clause = m.Groups[2].Value.Trim();
                    Match onlyMatch = Regex.Match(clause, @"^ONLY\s*:\s*(.*)$", RegexOptions.IgnoreCase);
                    string itemsText = onlyMatch.Success ? onlyMatch.Groups[1].Value : clause;
                    if (onlyMatch.Success) onlyFilter = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (string rawItem in FortranExpressionParser.SplitTopLevel(itemsText, ','))
                    {
                        string item = rawItem.Trim();
                        if (string.IsNullOrEmpty(item)) continue;
                        int arrowIdx = item.IndexOf("=>", StringComparison.Ordinal);
                        if (arrowIdx > 0)
                        {
                            string localName = item.Substring(0, arrowIdx).Trim();
                            string remoteName = item.Substring(arrowIdx + 2).Trim();
                            aliases[localName] = remoteName;
                            importedNames[localName] = remoteName;
                            requested.Add(remoteName);
                            if (onlyFilter != null) onlyFilter.Add(remoteName);
                        }
                        else
                        {
                            importedNames[item] = item;
                            requested.Add(item);
                            if (onlyFilter != null) onlyFilter.Add(item);
                        }
                    }
                }

                ModuleDefinition modDef = ResolveModuleDefinition(modName, sourceFilePath, requested);
                if (modDef == null) continue;

                ImportModuleSymbolsTransitive(
                    modDef, onlyFilter, visibleVars, visibleSubs, visibleTypes, visibleGenerics, visibleOperators,
                    visibleVarOwners, visibleSubOwners, visibleTypeOwners, visibleGenericOwners, visibleAbstractIfaces, visibleAbstractOwners,
                    importedTypeKeys, new HashSet<ModuleDefinition>(visitedMods), 0, currentModule, sourceFilePath, explicitOnlyVars, explicitOnlySubs);
            }

            // Own module members always visible
            if (!string.IsNullOrEmpty(currentModule))
            {
                ModuleDefinition ownMod = FindScannedModule(sourceFilePath, currentModule);
                if (ownMod != null)
                {
                    bool isProcScope = parentContext != null;
                    foreach (var kvp in ownMod.Vars) { if (!isProcScope || !visibleVars.ContainsKey(kvp.Key)) { visibleVars[kvp.Key] = kvp.Value; visibleVarOwners[kvp.Key] = ownMod; } }
                    foreach (var kvp in ownMod.Subroutines) { if (!isProcScope || !visibleSubs.ContainsKey(kvp.Key)) { visibleSubs[kvp.Key] = kvp.Value; visibleSubOwners[kvp.Key] = ownMod; } }
                    foreach (var kvp in ownMod.Types) { if (!isProcScope || !visibleTypes.ContainsKey(kvp.Key)) { visibleTypes[kvp.Key] = kvp.Value; visibleTypeOwners[kvp.Key] = ownMod; importedTypeKeys.Add(kvp.Key); } }
                    foreach (var kvp in ownMod.GenericInterfaces) { if (!isProcScope || !visibleGenerics.ContainsKey(kvp.Key)) { visibleGenerics[kvp.Key] = kvp.Value; visibleGenericOwners[kvp.Key] = ownMod; } }
                    foreach (var kvp in ownMod.AbstractInterfaces) { if (!isProcScope || !visibleAbstractIfaces.ContainsKey(kvp.Key)) { visibleAbstractIfaces[kvp.Key] = kvp.Value; visibleAbstractOwners[kvp.Key] = ownMod; } }
                    foreach (var kvp in ownMod.GenericOperators) { if (!isProcScope || !visibleOperators.ContainsKey(kvp.Key)) visibleOperators[kvp.Key] = kvp.Value; }

                    var ownVisited = new HashSet<ModuleDefinition>(visitedMods) { ownMod };
                    foreach (string usedName in ownMod.UsedModules)
                    {
                        ModuleDefinition usedMod = ResolveModuleDefinition(usedName, ownMod.SourceFilePath, null);
                        ImportModuleSymbolsTransitive(
                            usedMod, null, visibleVars, visibleSubs, visibleTypes, visibleGenerics, visibleOperators,
                            visibleVarOwners, visibleSubOwners, visibleTypeOwners, visibleGenericOwners, visibleAbstractIfaces, visibleAbstractOwners,
                            importedTypeKeys, ownVisited, 1, currentModule, sourceFilePath, explicitOnlyVars, explicitOnlySubs);
                    }
                }
            }

            SeedBuiltInPortTypesAndProcs(visibleTypes, visibleSubs, visibleVars, visibleVarOwners, visibleSubOwners);

            var ctx = new SymbolContext(
                sourceFilePath,
                currentNamespace,
                currentClass,
                currentModule,
                localVars,
                visibleVars,
                visibleCommonVars,
                visibleTypes,
                visibleSubs,
                visibleGenerics,
                aliases,
                importedNames,
                ScanFormatLabels(unitLines));
            ctx.ParentContext = parentContext;
            ctx.GenericOperators = visibleOperators;
            ctx.VisibleVarOwners = visibleVarOwners;
            ctx.VisibleSubroutineOwners = visibleSubOwners;
            ctx.VisibleTypeOwners = visibleTypeOwners;
            ctx.VisibleGenericOwners = visibleGenericOwners;
            ctx.AbstractInterfaces = visibleAbstractIfaces;
            ctx.VisibleAbstractInterfaceOwners = visibleAbstractOwners;
            return ctx;
        }

        private static void SeedBuiltInPortTypesAndProcs(
            Dictionary<string, DerivedTypeInfo> visibleTypes,
            Dictionary<string, SubroutineSignature> visibleSubs,
            Dictionary<string, VariableInfo> visibleVars = null,
            Dictionary<string, ModuleDefinition> visibleVarOwners = null,
            Dictionary<string, ModuleDefinition> visibleSubOwners = null)
        {
            var portMod = new ModuleDefinition { Name = "IFPORT", CSharpClassName = "FortranPortLib", NamespaceName = "ConvertedFortran" };
            if (visibleVars != null)
            {
                Action<string, string, string> seedVar = (rawN, csN, csT) =>
                {
                    if (visibleVars.ContainsKey(rawN)) return;
                    visibleVars[rawN] = new VariableInfo { RawName = rawN, Name = csN, CSharpType = csT, IsConst = true, IsEmitConst = true };
                    if (visibleVarOwners != null) visibleVarOwners[rawN] = portMod;
                };
                seedVar("error_unit", "error_unit", "int");
                seedVar("output_unit", "output_unit", "int");
                seedVar("input_unit", "input_unit", "int");
                seedVar("int8", "int8", "int");
                seedVar("int16", "int16", "int");
                seedVar("int32", "int32", "int");
                seedVar("int64", "int64", "int");
                seedVar("real32", "real32", "int");
                seedVar("real64", "real64", "int");
                seedVar("real128", "real128", "int");
                seedVar("FILE$FIRST", "FILE_DLR_FIRST", "int");
                seedVar("FILE$LAST", "FILE_DLR_LAST", "int");
                seedVar("FILE$ERROR", "FILE_DLR_ERROR", "int");
                seedVar("FILE$CURDRIVE", "FILE_DLR_CURDRIVE", "string");
                seedVar("$MAXPATH", "_DLR_maxpath", "int");
                seedVar("$_MAX_PATH", "_DLR_maxpath", "int");
                seedVar("STARTF_USESHOWWINDOW", "STARTF_USESHOWWINDOW", "int");
                seedVar("SW_MINIMIZE", "SW_MINIMIZE", "int");
                seedVar("SW_HIDE", "SW_HIDE", "int");
                seedVar("SW_SHOWNORMAL", "SW_SHOWNORMAL", "int");
                seedVar("WAIT_OBJECT_0", "WAIT_OBJECT_0", "int");
                seedVar("INFINITE", "INFINITE", "int");
                seedVar("NULL", "NULL", "int");
                seedVar("null_character", "null_character", "string");
                seedVar("NULL_security_attributes", "NULL_security_attributes", "int");
                seedVar("SIG$BREAK", "SIG_DLR_BREAK", "int");
                seedVar("SIG$ABORT", "SIG_DLR_ABORT", "int");
                seedVar("SIG$TERM", "SIG_DLR_TERM", "int");
                seedVar("SIG$INT", "SIG_DLR_INT", "int");
                seedVar("FPE$INVALID", "FPE_DLR_INVALID", "int");
                seedVar("FPE$ZERODIVIDE", "FPE_DLR_ZERODIVIDE", "int");
                seedVar("FPE$OVERFLOW", "FPE_DLR_OVERFLOW", "int");
                seedVar("SRT$INTEGER4", "SRT_DLR_INTEGER4", "int");
            }
            var fi = new DerivedTypeInfo
            {
                RawName = "FILE$INFO",
                Name = "FILE_DLR_INFO",
                Fields = new List<VariableInfo>
                {
                    new VariableInfo { RawName = "name", Name = "name", CSharpType = "string", CharLength = 256 },
                    new VariableInfo { RawName = "length", Name = "length", CSharpType = "int" },
                    new VariableInfo { RawName = "creation", Name = "creation", CSharpType = "int" },
                    new VariableInfo { RawName = "lastwrite", Name = "lastwrite", CSharpType = "int" },
                    new VariableInfo { RawName = "permit", Name = "permit", CSharpType = "int" }
                }
            };
            if (!visibleTypes.ContainsKey("FILE$INFO")) visibleTypes["FILE$INFO"] = fi;
            if (!visibleTypes.ContainsKey("FILE_INFO")) visibleTypes["FILE_INFO"] = fi;
            if (!visibleTypes.ContainsKey("FILE_DLR_INFO")) visibleTypes["FILE_DLR_INFO"] = fi;

            var fi8 = new DerivedTypeInfo
            {
                RawName = "FILE$INFOI8",
                Name = "FILE_DLR_INFOI8",
                Fields = new List<VariableInfo>
                {
                    new VariableInfo { RawName = "name", Name = "name", CSharpType = "string", CharLength = 256 },
                    new VariableInfo { RawName = "length", Name = "length", CSharpType = "long" },
                    new VariableInfo { RawName = "creation", Name = "creation", CSharpType = "long" },
                    new VariableInfo { RawName = "lastwrite", Name = "lastwrite", CSharpType = "long" },
                    new VariableInfo { RawName = "permit", Name = "permit", CSharpType = "int" }
                }
            };
            if (!visibleTypes.ContainsKey("FILE$INFOI8")) visibleTypes["FILE$INFOI8"] = fi8;
            if (!visibleTypes.ContainsKey("FILE_INFOI8")) visibleTypes["FILE_INFOI8"] = fi8;
            if (!visibleTypes.ContainsKey("FILE_DLR_INFOI8")) visibleTypes["FILE_DLR_INFOI8"] = fi8;
            if (!visibleSubs.ContainsKey("GETFILEINFOQQ"))
            {
                visibleSubs["GETFILEINFOQQ"] = new SubroutineSignature
                {
                    RawName = "GETFILEINFOQQ",
                    Name = "GETFILEINFOQQ",
                    IsFunction = true,
                    ReturnType = "int",
                    ReturnElementType = "int",
                    Parameters = new List<SubroutineParameter>
                    {
                        new SubroutineParameter { Name = "files", RawName = "files", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                        new SubroutineParameter { Name = "info", RawName = "info", CSharpType = "FILE_DLR_INFO", ElementType = "FILE_DLR_INFO", Modifier = "ref" },
                        new SubroutineParameter { Name = "handle", RawName = "handle", CSharpType = "int", ElementType = "int", Modifier = "ref" }
                    }
                };
            }
            if (!visibleSubs.ContainsKey("GETFILEINFOQQI8"))
            {
                visibleSubs["GETFILEINFOQQI8"] = new SubroutineSignature
                {
                    RawName = "GETFILEINFOQQI8",
                    Name = "GETFILEINFOQQI8",
                    IsFunction = true,
                    ReturnType = "int",
                    ReturnElementType = "int",
                    Parameters = new List<SubroutineParameter>
                    {
                        new SubroutineParameter { Name = "files", RawName = "files", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                        new SubroutineParameter { Name = "info", RawName = "info", CSharpType = "FILE_DLR_INFOI8", ElementType = "FILE_DLR_INFOI8", Modifier = "ref" },
                        new SubroutineParameter { Name = "handle", RawName = "handle", CSharpType = "int", ElementType = "int", Modifier = "ref" }
                    }
                };
            }

            Action<string, string, List<SubroutineParameter>> seedPort = (fn, retType, parms) =>
            {
                if (!visibleSubs.ContainsKey(fn))
                {
                    visibleSubs[fn] = new SubroutineSignature
                    {
                        RawName = fn,
                        Name = fn,
                        IsFunction = retType != "void",
                        ReturnType = retType,
                        ReturnElementType = retType,
                        Parameters = parms
                    };
                }
            };
            seedPort("GETENVQQ", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "name", RawName = "name", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "val", RawName = "val", CSharpType = "string", ElementType = "string", Modifier = "out" }
            });
            seedPort("FULLPATHQQ", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "rel", RawName = "rel", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "full", RawName = "full", CSharpType = "string", ElementType = "string", Modifier = "out" }
            });
            seedPort("GETCWD", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "dir", RawName = "dir", CSharpType = "string", ElementType = "string", Modifier = "out" }
            });
            seedPort("GETLOG", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "user", RawName = "user", CSharpType = "string", ElementType = "string", Modifier = "out" }
            });
            seedPort("SETENVQQ", "bool", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "env", RawName = "env", CSharpType = "string", ElementType = "string", Modifier = string.Empty }
            });
            seedPort("RENAMEFILEQQ", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "oldName", RawName = "oldName", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "newName", RawName = "newName", CSharpType = "string", ElementType = "string", Modifier = string.Empty }
            });
            seedPort("DELFILESQQ", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "pattern", RawName = "pattern", CSharpType = "string", ElementType = "string", Modifier = string.Empty }
            });
            seedPort("CHANGEDIRQQ", "bool", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "dir", RawName = "dir", CSharpType = "string", ElementType = "string", Modifier = string.Empty }
            });
            seedPort("MAKEDIRQQ", "bool", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "dir", RawName = "dir", CSharpType = "string", ElementType = "string", Modifier = string.Empty }
            });
            seedPort("SYSTEMQQ", "bool", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "cmd", RawName = "cmd", CSharpType = "string", ElementType = "string", Modifier = string.Empty }
            });
            seedPort("SYSTEM", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "cmd", RawName = "cmd", CSharpType = "string", ElementType = "string", Modifier = string.Empty }
            });
            seedPort("SLEEPQQ", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "ms", RawName = "ms", CSharpType = "int", ElementType = "int", Modifier = string.Empty }
            });
            seedPort("SORTQQ", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "arr", RawName = "arr", CSharpType = "int[]", ElementType = "int", IsArray = true, Rank = 1, Modifier = string.Empty },
                new SubroutineParameter { Name = "count", RawName = "count", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "size", RawName = "size", CSharpType = "int", ElementType = "int", Modifier = string.Empty }
            });
            seedPort("TRACEBACKQQ", "void", new List<SubroutineParameter>());
            seedPort("FDATE", "string", new List<SubroutineParameter>());
            seedPort("IERRNO", "int", new List<SubroutineParameter>());
            seedPort("OMP_GET_THREAD_NUM", "int", new List<SubroutineParameter>());
            seedPort("OMP_GET_NUM_THREADS", "int", new List<SubroutineParameter>());
            seedPort("LOADLIBRARY", "long", new List<SubroutineParameter> { new SubroutineParameter { Name = "name", RawName = "name", CSharpType = "string", ElementType = "string", Modifier = string.Empty } });
            seedPort("GETPROCADDRESS", "long", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "hMod", RawName = "hMod", CSharpType = "long", ElementType = "long", Modifier = string.Empty },
                new SubroutineParameter { Name = "proc", RawName = "proc", CSharpType = "string", ElementType = "string", Modifier = string.Empty }
            });
            seedPort("FREELIBRARY", "bool", new List<SubroutineParameter> { new SubroutineParameter { Name = "hMod", RawName = "hMod", CSharpType = "long", ElementType = "long", Modifier = string.Empty } });
            seedPort("GETDRIVESQQ", "string", new List<SubroutineParameter>());
            seedPort("STAT", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "path", RawName = "path", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "statb", RawName = "statb", CSharpType = "int[]", ElementType = "int", IsArray = true, Rank = 1, Modifier = string.Empty }
            });

            var tStartup = new DerivedTypeInfo
            {
                RawName = "T_STARTUPINFO",
                Name = "T_STARTUPINFO",
                Fields = new List<VariableInfo>
                {
                    new VariableInfo { RawName = "cb", Name = "cb", CSharpType = "int" },
                    new VariableInfo { RawName = "lpReserved", Name = "lpReserved", CSharpType = "string" },
                    new VariableInfo { RawName = "lpDesktop", Name = "lpDesktop", CSharpType = "string" },
                    new VariableInfo { RawName = "lpTitle", Name = "lpTitle", CSharpType = "string" },
                    new VariableInfo { RawName = "dwX", Name = "dwX", CSharpType = "int" },
                    new VariableInfo { RawName = "dwY", Name = "dwY", CSharpType = "int" },
                    new VariableInfo { RawName = "dwXSize", Name = "dwXSize", CSharpType = "int" },
                    new VariableInfo { RawName = "dwYSize", Name = "dwYSize", CSharpType = "int" },
                    new VariableInfo { RawName = "dwXCountChars", Name = "dwXCountChars", CSharpType = "int" },
                    new VariableInfo { RawName = "dwYCountChars", Name = "dwYCountChars", CSharpType = "int" },
                    new VariableInfo { RawName = "dwFillAttribute", Name = "dwFillAttribute", CSharpType = "int" },
                    new VariableInfo { RawName = "dwflags", Name = "dwflags", CSharpType = "int" },
                    new VariableInfo { RawName = "wshowwindow", Name = "wshowwindow", CSharpType = "int" },
                    new VariableInfo { RawName = "cbReserved2", Name = "cbReserved2", CSharpType = "int" },
                    new VariableInfo { RawName = "lpReserved2", Name = "lpReserved2", CSharpType = "int" },
                    new VariableInfo { RawName = "hStdInput", Name = "hStdInput", CSharpType = "long" },
                    new VariableInfo { RawName = "hStdOutput", Name = "hStdOutput", CSharpType = "long" },
                    new VariableInfo { RawName = "hStdError", Name = "hStdError", CSharpType = "long" }
                }
            };
            if (!visibleTypes.ContainsKey("T_STARTUPINFO")) visibleTypes["T_STARTUPINFO"] = tStartup;

            var tProcInfo = new DerivedTypeInfo
            {
                RawName = "T_PROCESS_INFORMATION",
                Name = "T_PROCESS_INFORMATION",
                Fields = new List<VariableInfo>
                {
                    new VariableInfo { RawName = "hprocess", Name = "hprocess", CSharpType = "long" },
                    new VariableInfo { RawName = "hthread", Name = "hthread", CSharpType = "long" },
                    new VariableInfo { RawName = "dwprocessid", Name = "dwprocessid", CSharpType = "int" },
                    new VariableInfo { RawName = "dwthreadid", Name = "dwthreadid", CSharpType = "int" }
                }
            };
            if (!visibleTypes.ContainsKey("T_PROCESS_INFORMATION")) visibleTypes["T_PROCESS_INFORMATION"] = tProcInfo;

            seedPort("GETDRIVEDIRQQ", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "dir", RawName = "dir", CSharpType = "string", ElementType = "string", Modifier = "ref" }
            });
            seedPort("NLSFORMATCURRENCY", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "outStr", RawName = "outStr", CSharpType = "string", ElementType = "string", Modifier = "out" },
                new SubroutineParameter { Name = "inStr", RawName = "inStr", CSharpType = "string", ElementType = "string", Modifier = string.Empty }
            });
            seedPort("RAISEQQ", "int", new List<SubroutineParameter> { new SubroutineParameter { Name = "sig", RawName = "sig", CSharpType = "int", ElementType = "int", Modifier = string.Empty } });
            seedPort("ABORT", "void", new List<SubroutineParameter> { new SubroutineParameter { Name = "msg", RawName = "msg", CSharpType = "string", ElementType = "string", Modifier = string.Empty } });
            seedPort("CHDIR", "int", new List<SubroutineParameter> { new SubroutineParameter { Name = "dir", RawName = "dir", CSharpType = "string", ElementType = "string", Modifier = string.Empty } });
            seedPort("SLEEP", "void", new List<SubroutineParameter> { new SubroutineParameter { Name = "seconds", RawName = "seconds", CSharpType = "int", ElementType = "int", Modifier = string.Empty } });
            seedPort("OMP_SET_NUM_THREADS", "void", new List<SubroutineParameter> { new SubroutineParameter { Name = "n", RawName = "n", CSharpType = "int", ElementType = "int", Modifier = string.Empty } });
            seedPort("DATE_TIME", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "sdate", RawName = "sdate", CSharpType = "string", ElementType = "string", Modifier = "out" },
                new SubroutineParameter { Name = "stime", RawName = "stime", CSharpType = "string", ElementType = "string", Modifier = "out" }
            });
            seedPort("REMOVE_NULL", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "s", RawName = "s", CSharpType = "string", ElementType = "string", Modifier = "ref" }
            });
            seedPort("DNR2RR", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "nrow", RawName = "nrow", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "ncol", RawName = "ncol", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "a", RawName = "a", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "lda", RawName = "lda", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "nrm2", RawName = "nrm2", CSharpType = "double", ElementType = "double", Modifier = "out" }
            });
            seedPort("DGEMM", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "transa", RawName = "transa", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "transb", RawName = "transb", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "m", RawName = "m", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "n", RawName = "n", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "k", RawName = "k", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "alpha", RawName = "alpha", CSharpType = "double", ElementType = "double", Modifier = string.Empty },
                new SubroutineParameter { Name = "a", RawName = "a", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "lda", RawName = "lda", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "b", RawName = "b", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "ldb", RawName = "ldb", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "beta", RawName = "beta", CSharpType = "double", ElementType = "double", Modifier = string.Empty },
                new SubroutineParameter { Name = "c", RawName = "c", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "ldc", RawName = "ldc", CSharpType = "int", ElementType = "int", Modifier = string.Empty }
            });
            seedPort("DMRRRR", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "ra", RawName = "ra", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "ca", RawName = "ca", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "a", RawName = "a", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "lda", RawName = "lda", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "rb", RawName = "rb", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "cb", RawName = "cb", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "b", RawName = "b", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "ldb", RawName = "ldb", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "rc", RawName = "rc", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "cc", RawName = "cc", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "c", RawName = "c", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "ldc", RawName = "ldc", CSharpType = "int", ElementType = "int", Modifier = string.Empty }
            });
            seedPort("DMXTYF", "void", new List<SubroutineParameter>(visibleSubs["DMRRRR"].Parameters));
            seedPort("DMXYTF", "void", new List<SubroutineParameter>(visibleSubs["DMRRRR"].Parameters));
            seedPort("DGESV", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "n", RawName = "n", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "nrhs", RawName = "nrhs", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "a", RawName = "a", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "lda", RawName = "lda", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "ipiv", RawName = "ipiv", CSharpType = "int[]", ElementType = "int", IsArray = true, Rank = 1, Modifier = string.Empty },
                new SubroutineParameter { Name = "b", RawName = "b", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "ldb", RawName = "ldb", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "info", RawName = "info", CSharpType = "int", ElementType = "int", Modifier = "out" }
            });
            seedPort("DLSLRG", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "n", RawName = "n", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "a", RawName = "a", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "lda", RawName = "lda", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "b", RawName = "b", CSharpType = "double[]", ElementType = "double", IsArray = true, Rank = 1, Modifier = string.Empty },
                new SubroutineParameter { Name = "ipath", RawName = "ipath", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "x", RawName = "x", CSharpType = "double[]", ElementType = "double", IsArray = true, Rank = 1, Modifier = string.Empty }
            });
            seedPort("DPOTRF", "void", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "uplo", RawName = "uplo", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "n", RawName = "n", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "a", RawName = "a", CSharpType = "Array", ElementType = "Array", Modifier = string.Empty },
                new SubroutineParameter { Name = "lda", RawName = "lda", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "info", RawName = "info", CSharpType = "int", ElementType = "int", Modifier = "out" }
            });
            seedPort("DPOTRI", "void", new List<SubroutineParameter>(visibleSubs["DPOTRF"].Parameters));
            if (visibleSubOwners != null)
            {
                foreach (string pk in new[] { "LNBLNK", "RINDEX", "RTC", "GETDRIVEDIRQQ", "NLSFORMATCURRENCY", "RAISEQQ", "ABORT", "CHDIR", "SLEEP", "OMP_SET_NUM_THREADS", "DATE_TIME", "REMOVE_NULL", "DNR2RR", "DGEMM", "DMRRRR", "DMXTYF", "DMXYTF", "DGESV", "DLSLRG", "DPOTRF", "DPOTRI" })
                    if (!visibleSubOwners.ContainsKey(pk)) visibleSubOwners[pk] = portMod;
            }
            seedPort("CreateProcess", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "appName", RawName = "appName", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "cmdLine", RawName = "cmdLine", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "procAttr", RawName = "procAttr", CSharpType = "object", ElementType = "object", Modifier = string.Empty },
                new SubroutineParameter { Name = "threadAttr", RawName = "threadAttr", CSharpType = "object", ElementType = "object", Modifier = string.Empty },
                new SubroutineParameter { Name = "inheritHandles", RawName = "inheritHandles", CSharpType = "bool", ElementType = "bool", Modifier = string.Empty },
                new SubroutineParameter { Name = "creationFlags", RawName = "creationFlags", CSharpType = "int", ElementType = "int", Modifier = string.Empty },
                new SubroutineParameter { Name = "env", RawName = "env", CSharpType = "object", ElementType = "object", Modifier = string.Empty },
                new SubroutineParameter { Name = "curDir", RawName = "curDir", CSharpType = "string", ElementType = "string", Modifier = string.Empty },
                new SubroutineParameter { Name = "si", RawName = "si", CSharpType = "T_STARTUPINFO", ElementType = "T_STARTUPINFO", Modifier = "ref" },
                new SubroutineParameter { Name = "pi", RawName = "pi", CSharpType = "T_PROCESS_INFORMATION", ElementType = "T_PROCESS_INFORMATION", Modifier = "out" }
            });
            seedPort("WaitForSingleObject", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "handle", RawName = "handle", CSharpType = "long", ElementType = "long", Modifier = string.Empty },
                new SubroutineParameter { Name = "ms", RawName = "ms", CSharpType = "int", ElementType = "int", Modifier = string.Empty }
            });
            seedPort("getexitcodeprocess", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "handle", RawName = "handle", CSharpType = "long", ElementType = "long", Modifier = string.Empty },
                new SubroutineParameter { Name = "lpExitCodePtr", RawName = "lpExitCodePtr", CSharpType = "int", ElementType = "int", Modifier = string.Empty }
            });
            seedPort("CloseHandle", "int", new List<SubroutineParameter>
            {
                new SubroutineParameter { Name = "handle", RawName = "handle", CSharpType = "long", ElementType = "long", Modifier = string.Empty }
            });
        }

        private SymbolContext CreateEmptyContext()
        {
            var types = new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in _globalTypesByName) if (kvp.Value.Count > 0) types[kvp.Key] = kvp.Value[0];
            return new SymbolContext(null, "ConvertedFortran", null, null, null, null, null, types, null, null, null, null, null);
        }

        private void ImportModuleSymbolsTransitive(
            ModuleDefinition mod,
            HashSet<string> onlyFilter,
            Dictionary<string, VariableInfo> visibleVars,
            Dictionary<string, SubroutineSignature> visibleSubs,
            Dictionary<string, DerivedTypeInfo> visibleTypes,
            Dictionary<string, List<string>> visibleGenerics,
            Dictionary<string, string> visibleOperators,
            Dictionary<string, ModuleDefinition> visibleVarOwners,
            Dictionary<string, ModuleDefinition> visibleSubOwners,
            Dictionary<string, ModuleDefinition> visibleTypeOwners,
            Dictionary<string, ModuleDefinition> visibleGenericOwners,
            Dictionary<string, SubroutineSignature> visibleAbstractIfaces,
            Dictionary<string, ModuleDefinition> visibleAbstractOwners,
            HashSet<string> importedTypeKeys,
            HashSet<ModuleDefinition> visited,
            int depth,
            string currentModule,
            string callerFilePath = null,
            HashSet<string> explicitOnlyVars = null,
            HashSet<string> explicitOnlySubs = null)
        {
            if (mod == null || depth > 4 || !visited.Add(mod)) return;
            bool sameMod = !string.IsNullOrEmpty(currentModule) && string.Equals(mod.Name, currentModule, StringComparison.OrdinalIgnoreCase);

            Func<string, ModuleDefinition, ModuleDefinition> resolveTransMod = (uName, fallbackMod) =>
            {
                if (!string.IsNullOrEmpty(callerFilePath))
                {
                    ModuleDefinition mCaller = ResolveModuleDefinition(uName, callerFilePath, null);
                    if (mCaller != null)
                    {
                        string cDir = Path.GetDirectoryName(callerFilePath) ?? string.Empty;
                        string mDir = string.IsNullOrEmpty(mCaller.SourceFilePath) ? string.Empty : (Path.GetDirectoryName(mCaller.SourceFilePath) ?? string.Empty);
                        if (_projectIndex.ShareProject(callerFilePath, mCaller.SourceFilePath) ||
                            (!string.IsNullOrEmpty(cDir) && string.Equals(cDir, mDir, StringComparison.OrdinalIgnoreCase)))
                            return mCaller;
                    }
                }
                return ResolveModuleDefinition(uName, fallbackMod != null ? fallbackMod.SourceFilePath : null, null);
            };

            Func<ModuleDefinition, string, HashSet<ModuleDefinition>, Tuple<DerivedTypeInfo, ModuleDefinition>> findTypeInTree = null;
            findTypeInTree = (curMod, tk, seenMods) =>
            {
                if (curMod == null || string.IsNullOrEmpty(tk) || !seenMods.Add(curMod)) return null;
                if (curMod.Types.TryGetValue(tk, out DerivedTypeInfo foundDt))
                    return Tuple.Create(foundDt, curMod);
                foundDt = curMod.Types.Values.FirstOrDefault(x => string.Equals(x.Name, tk, StringComparison.OrdinalIgnoreCase));
                if (foundDt != null) return Tuple.Create(foundDt, curMod);
                foreach (string un in curMod.UsedModules)
                {
                    ModuleDefinition nextM = resolveTransMod(un, curMod);
                    var subRes = findTypeInTree(nextM, tk, seenMods);
                    if (subRes != null) return subRes;
                }
                return null;
            };

            Action<string> importTypeAndDeps = null;
            importTypeAndDeps = typeKey =>
            {
                if (string.IsNullOrEmpty(typeKey)) return;
                var found = findTypeInTree(mod, typeKey, new HashSet<ModuleDefinition>());
                if (found == null) return;
                DerivedTypeInfo dt = found.Item1;
                ModuleDefinition ownerM = found.Item2;
                string key = dt.RawName ?? dt.Name;
                if (!visibleTypes.ContainsKey(key) || (depth == 0 && !importedTypeKeys.Contains(key)))
                {
                    visibleTypes[key] = dt;
                    visibleTypeOwners[key] = ownerM;
                    importedTypeKeys.Add(key);
                    foreach (var f in dt.Fields)
                    {
                        if (f.IsDerivedType && !string.Equals(f.CSharpType, dt.Name, StringComparison.OrdinalIgnoreCase))
                            importTypeAndDeps(f.CSharpType);
                    }
                    if (!string.IsNullOrEmpty(dt.BaseTypeName))
                        importTypeAndDeps(dt.BaseTypeName);
                }
            };

            foreach (var kvp in mod.Types)
            {
                if (onlyFilter != null && !onlyFilter.Contains(kvp.Key)) continue;
                if (depth == 0 || !importedTypeKeys.Contains(kvp.Key))
                {
                    visibleTypes[kvp.Key] = kvp.Value;
                    visibleTypeOwners[kvp.Key] = mod;
                    importedTypeKeys.Add(kvp.Key);
                    foreach (var f in kvp.Value.Fields)
                    {
                        if (f.IsDerivedType) importTypeAndDeps(f.CSharpType);
                    }
                }
            }
            foreach (var kvp in mod.Vars)
            {
                if (!sameMod && kvp.Value.IsPrivate) continue;
                if (onlyFilter != null && !onlyFilter.Contains(kvp.Key)) continue;
                bool isExplicitOnly = (depth == 0 && onlyFilter != null);
                if (isExplicitOnly) explicitOnlyVars?.Add(kvp.Key);
                if (isExplicitOnly || (depth == 0 && (explicitOnlyVars == null || !explicitOnlyVars.Contains(kvp.Key))) || !visibleVars.ContainsKey(kvp.Key))
                {
                    visibleVars[kvp.Key] = kvp.Value;
                    visibleVarOwners[kvp.Key] = mod;
                }
                if (onlyFilter != null && kvp.Value.IsDerivedType)
                    importTypeAndDeps(kvp.Value.CSharpType);
            }
            foreach (var kvp in mod.Subroutines)
            {
                if (onlyFilter != null && !onlyFilter.Contains(kvp.Key)) continue;
                bool isExplicitOnly = (depth == 0 && onlyFilter != null);
                if (isExplicitOnly) explicitOnlySubs?.Add(kvp.Key);
                if (isExplicitOnly || (depth == 0 && (explicitOnlySubs == null || !explicitOnlySubs.Contains(kvp.Key))) || !visibleSubs.ContainsKey(kvp.Key))
                {
                    visibleSubs[kvp.Key] = kvp.Value;
                    visibleSubOwners[kvp.Key] = mod;
                }
                if (onlyFilter != null)
                {
                    foreach (var p in kvp.Value.Parameters) importTypeAndDeps(p.ElementType);
                    if (kvp.Value.IsFunction) importTypeAndDeps(kvp.Value.ReturnElementType);
                }
            }
            foreach (var kvp in mod.GenericInterfaces)
            {
                if (onlyFilter != null && !onlyFilter.Contains(kvp.Key)) continue;
                if (depth == 0 || !visibleGenerics.ContainsKey(kvp.Key))
                {
                    visibleGenerics[kvp.Key] = kvp.Value;
                    visibleGenericOwners[kvp.Key] = mod;
                }
                if (onlyFilter != null)
                {
                    foreach (string procName in kvp.Value)
                    {
                        if (mod.Subroutines.TryGetValue(procName, out SubroutineSignature gSub))
                        {
                            foreach (var p in gSub.Parameters) importTypeAndDeps(p.ElementType);
                            if (gSub.IsFunction) importTypeAndDeps(gSub.ReturnElementType);
                        }
                    }
                }
            }
            foreach (var kvp in mod.AbstractInterfaces)
            {
                if (depth == 0 || !visibleAbstractIfaces.ContainsKey(kvp.Key))
                {
                    visibleAbstractIfaces[kvp.Key] = kvp.Value;
                    visibleAbstractOwners[kvp.Key] = mod;
                }
            }
            foreach (var kvp in mod.GenericOperators)
            {
                if (depth == 0 || !visibleOperators.ContainsKey(kvp.Key)) visibleOperators[kvp.Key] = kvp.Value;
            }

            foreach (string usedName in mod.UsedModules)
            {
                ModuleDefinition nextMod = resolveTransMod(usedName, mod);
                ImportModuleSymbolsTransitive(
                    nextMod, onlyFilter, visibleVars, visibleSubs, visibleTypes, visibleGenerics, visibleOperators,
                    visibleVarOwners, visibleSubOwners, visibleTypeOwners, visibleGenericOwners, visibleAbstractIfaces, visibleAbstractOwners,
                    importedTypeKeys, visited, depth + 1, currentModule, callerFilePath, explicitOnlyVars, explicitOnlySubs);
            }
        }

        private void CanonicalizeDeclaredVariables(Dictionary<string, VariableInfo> vars, SymbolContext ctx, ModuleDefinition ownerMod = null)
        {
            if (vars == null) return;
            foreach (var v in vars.Values)
            {
                CanonicalizeVariableWithContext(v, ctx, ownerMod);
            }
        }

        private void CanonicalizeVariableWithContext(VariableInfo v, SymbolContext ctx, ModuleDefinition ownerMod = null)
        {
            if (v == null) return;
            if (string.Equals(v.CSharpType, "c_ptr", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(v.CSharpType, "c_funptr", StringComparison.OrdinalIgnoreCase))
            {
                v.CSharpType = "object";
                v.IsDerivedType = false;
                return;
            }
            if (!v.IsDerivedType) return;
            DerivedTypeInfo dt = ctx != null ? ctx.ResolveType(v.CSharpType) : null;
            if (dt == null) dt = ResolveDerivedTypeGlobal(v.CSharpType, ownerMod, ctx != null ? ctx.SourceFilePath : null);
            if (dt != null) v.CSharpType = dt.Name;
        }

        private void CanonicalizeSignatureInContext(SubroutineSignature sig, SymbolContext ctx, ModuleDefinition ownerMod = null)
        {
            if (sig == null) return;
            foreach (var p in sig.Parameters)
            {
                if (string.Equals(p.ElementType, "c_ptr", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.ElementType, "c_funptr", StringComparison.OrdinalIgnoreCase))
                {
                    p.ElementType = "object";
                    p.CSharpType = p.IsArray ? (p.Rank <= 1 ? "object[]" : "object[" + new string(',', p.Rank - 1) + "]") : "object";
                    continue;
                }

                DerivedTypeInfo dt = ResolveDerivedTypeForSig(p.ElementType, sig, ownerMod, out ModuleDefinition dtMod);
                if (dt != null)
                {
                    p.ElementType = dt.Name;
                    p.CSharpType = p.IsArray ? (p.Rank <= 1 ? dt.Name + "[]" : dt.Name + "[" + new string(',', p.Rank - 1) + "]") : dt.Name;
                    if (dtMod != null) { p.TypeOwnerModule = dtMod.Name; p.TypeOwnerNamespace = dtMod.NamespaceName; }
                    else { p.TypeOwnerModule = dt.OwnerModule; p.TypeOwnerNamespace = dt.OwnerNamespace; }
                }
            }
            if (sig.IsFunction && !string.IsNullOrEmpty(sig.ReturnElementType))
            {
                if (string.Equals(sig.ReturnElementType, "c_ptr", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(sig.ReturnElementType, "c_funptr", StringComparison.OrdinalIgnoreCase))
                {
                    sig.ReturnElementType = "object";
                    sig.ReturnType = sig.IsReturnArray ? (sig.ReturnRank <= 1 ? "object[]" : "object[" + new string(',', sig.ReturnRank - 1) + "]") : "object";
                }
                else
                {
                    DerivedTypeInfo rdt = ctx != null ? ctx.ResolveType(sig.ReturnElementType) : null;
                    if (rdt == null) rdt = ResolveDerivedTypeGlobal(sig.ReturnElementType, ownerMod, sig.SourceFilePath);
                    if (rdt != null)
                    {
                        sig.ReturnElementType = rdt.Name;
                        sig.ReturnType = sig.IsReturnArray ? (sig.ReturnRank <= 1 ? rdt.Name + "[]" : rdt.Name + "[" + new string(',', sig.ReturnRank - 1) + "]") : rdt.Name;
                    }
                }
            }
        }

        private void EmitModule(StringBuilder sb, string rawModuleName, ModuleDefinition modDef, List<string> body, string sourceFilePath, HashSet<string> extraImports, List<string> leadingComments = null)
        {
            string modCsName = modDef != null ? modDef.CSharpClassName : FortranIdentifierHelper.SanitizeTypeOrNamespaceName(rawModuleName);
            string modNs = modDef != null ? modDef.NamespaceName : "ConvertedFortran";

            sb.AppendLine("    public static class " + modCsName);
            sb.AppendLine("    {");
            if (leadingComments != null && leadingComments.Count > 0)
            {
                foreach (string c in leadingComments) AppendIndented(sb, 2, c);
            }

            int containsIdx = FindTopLevelContainsIndex(body);
            List<string> specLines = containsIdx >= 0 ? body.GetRange(0, containsIdx) : body;
            List<string> procLines = containsIdx >= 0 ? body.GetRange(containsIdx + 1, body.Count - containsIdx - 1) : new List<string>();

            var modVars = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            SymbolContext specContext = BuildContext(sourceFilePath, modNs, modCsName, rawModuleName, specLines, modVars);
            specContext.IsModuleScope = true;

            var localTypes = modDef != null ? modDef.Types : new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
            List<string> remainingSpecs = ExtractAndEmitDerivedTypes(sb, specLines, rawModuleName, modNs, localTypes, 2, null, specContext);
            foreach (var kvp in localTypes)
            {
                specContext.Types[kvp.Key] = kvp.Value;
                specContext.VisibleTypeOwners.Remove(kvp.Key);
            }
            if (modDef != null)
            {
                foreach (var kvp in modDef.AbstractInterfaces)
                {
                    specContext.AbstractInterfaces[kvp.Key] = kvp.Value;
                    string delName = FortranIdentifierHelper.SanitizeTypeOrNamespaceName(kvp.Value.RawName ?? kvp.Key);
                    if (localTypes.ContainsKey(delName) || modDef.Vars.ContainsKey(kvp.Key) || modDef.Subroutines.ContainsKey(kvp.Key))
                        continue;
                    CanonicalizeSignatureInContext(kvp.Value, specContext, modDef);
                    string delRet = kvp.Value.IsFunction
                        ? QualifyTypeForEmit(specContext, kvp.Value.ReturnElementType ?? kvp.Value.ReturnType, kvp.Value.IsReturnArray, kvp.Value.ReturnRank)
                        : "void";
                    AppendIndented(sb, 2, "public delegate " + delRet + " " + delName + "(" + BuildParameterSignature(kvp.Value, null, specContext) + ");");
                }
            }
            List<string> cleanSpecs = StripInterfaceBlocks(remainingSpecs);

            Dictionary<string, VariableInfo> parsedSpecs = ScanSpecifications(cleanSpecs, specContext, null, true);
            foreach (var kvp in parsedSpecs) modVars[kvp.Key] = kvp.Value;
            CanonicalizeDeclaredVariables(modVars, specContext, modDef);

            if (modDef != null)
            {
                foreach (var kvp in modVars)
                {
                    if (modDef.Vars.TryGetValue(kvp.Key, out VariableInfo prevVar))
                        kvp.Value.IsEmitConst = prevVar.IsEmitConst;
                    modDef.Vars[kvp.Key] = kvp.Value;
                }
            }

            foreach (string rawLine in cleanSpecs)
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                if (line.StartsWith("//")) { AppendIndented(sb, 2, line); continue; }
                if (UseRegex.IsMatch(line)) { AppendIndented(sb, 2, "// " + line); continue; }
                bool isTopLevelAssign = FortranExpressionParser.FindAssignmentEquals(line) > 0;
                if (!isTopLevelAssign &&
                    (ImplicitStmtRegex.IsMatch(line) ||
                     StandaloneAttrRegex.IsMatch(line) ||
                     DimensionStmtRegex.IsMatch(line) ||
                     EquivalenceStmtRegex.IsMatch(line) ||
                     CommonStmtRegex.IsMatch(line) ||
                     DataStmtRegex.IsMatch(line)))
                {
                    if (Regex.IsMatch(line, @"^DATA\b", RegexOptions.IgnoreCase))
                        AppendIndented(sb, 2, "// " + line);
                    continue;
                }

                if (TryParseDeclaration(line, out _)) continue;
                AppendIndented(sb, 2, "// " + line);
            }

            // Emit all module fields once (deduplicated & with merged DIMENSION/PARAMETER/ALLOCATABLE attributes)
            var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in modVars.Values)
            {
                if (v.IsExternal || v.IsCommon) continue;
                if (modDef != null && modDef.ExternalInterfaces.ContainsKey(v.RawName ?? v.Name)) continue;
                if (!emitted.Add(v.Name)) continue;
                EmitVariableDeclaration(sb, 2, v, specContext, true);
            }

            if (procLines.Count > 0) sb.AppendLine();

            var concreteProcsEmitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int idx = 0;
            while (idx < procLines.Count)
            {
                string line = procLines[idx].Trim();
                if (string.IsNullOrEmpty(line)) { idx++; continue; }
                if (line.StartsWith("//")) { AppendIndented(sb, 2, line); idx++; continue; }

                if (TryParseSubroutineHeader(line, out string subHName, out _))
                {
                    int endIdx = FindBlockEnd(procLines, idx, "SUBROUTINE");
                    concreteProcsEmitted.Add(FortranIdentifierHelper.SanitizeIdentifier(subHName));
                    EmitSubroutine(sb, line, procLines.GetRange(idx + 1, endIdx - idx - 1), rawModuleName, modNs, modCsName, sourceFilePath, false, extraImports, specContext);
                    idx = endIdx + 1;
                    continue;
                }
                if (TryParseFunctionHeader(line, out _, out _, out string fnHName, out _, out _))
                {
                    int endIdx = FindBlockEnd(procLines, idx, "FUNCTION");
                    concreteProcsEmitted.Add(FortranIdentifierHelper.SanitizeIdentifier(fnHName));
                    EmitFunction(sb, line, procLines.GetRange(idx + 1, endIdx - idx - 1), rawModuleName, modNs, modCsName, sourceFilePath, false, extraImports, specContext);
                    idx = endIdx + 1;
                    continue;
                }
                idx++;
            }

            // Emit external explicit INTERFACE stubs declared in module specification part
            if (modDef != null && modDef.ExternalInterfaces.Count > 0)
            {
                foreach (var extSig in modDef.ExternalInterfaces.Values)
                {
                    if (!concreteProcsEmitted.Add(extSig.Name) || localTypes.ContainsKey(extSig.RawName ?? extSig.Name)) continue;
                    CanonicalizeSignatureInContext(extSig, specContext, modDef);
                    string extRet = extSig.IsFunction
                        ? QualifyTypeForEmit(specContext, extSig.ReturnElementType ?? extSig.ReturnType, extSig.IsReturnArray, extSig.ReturnRank)
                        : "void";
                    AppendIndented(sb, 2, "public static " + extRet + " " + extSig.Name + "(" + BuildParameterSignature(extSig, null, specContext) + ")");
                    AppendIndented(sb, 2, "{");
                    foreach (var p in extSig.Parameters)
                    {
                        if (p.Modifier == "out")
                        {
                            string pt = QualifyTypeForEmit(specContext, p.ElementType ?? p.CSharpType, p.IsArray, p.Rank);
                            AppendIndented(sb, 3, p.Name + " = default(" + pt + ");");
                        }
                    }
                    if (extSig.IsFunction) AppendIndented(sb, 3, "return default(" + extRet + ");");
                    AppendIndented(sb, 2, "}");
                    sb.AppendLine();
                }
            }

            // Emit generic interface forwarding overloads on the module class
            if (modDef != null && modDef.GenericInterfaces.Count > 0)
            {
                foreach (var genKvp in modDef.GenericInterfaces)
                {
                    string genCsName = FortranIdentifierHelper.SanitizeIdentifier(genKvp.Key);
                    if (string.Equals(genCsName, modCsName, StringComparison.OrdinalIgnoreCase) ||
                        modDef.Subroutines.ContainsKey(genKvp.Key) ||
                        modDef.Types.ContainsKey(genKvp.Key) ||
                        modDef.Vars.ContainsKey(genKvp.Key) ||
                        modDef.AbstractInterfaces.ContainsKey(genKvp.Key))
                        continue;

                    var seenSigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string procName in genKvp.Value)
                    {
                        SubroutineSignature target = null;
                        if (!modDef.Subroutines.TryGetValue(procName, out target))
                            target = specContext.ResolveSubroutine(procName, out _);
                        if (target == null || string.Equals(target.Name, genCsName, StringComparison.OrdinalIgnoreCase)) continue;

                        CanonicalizeSignatureInContext(target, specContext, modDef);
                        string sigKey = string.Join("|", target.Parameters.Select(p =>
                            (p.Modifier == "out" ? "ref" : (p.Modifier ?? "")) + ":" + p.CSharpType)) +
                            "|opt:" + target.Parameters.Count(p => p.IsOptional);
                        if (!seenSigs.Add(sigKey)) continue;

                        string retType = target.IsFunction
                            ? QualifyTypeForEmit(specContext, target.ReturnElementType ?? target.ReturnType, target.IsReturnArray, target.ReturnRank)
                            : "void";
                        var callArgs = new List<string>();
                        foreach (var p in target.Parameters)
                            callArgs.Add((string.IsNullOrEmpty(p.Modifier) ? "" : p.Modifier + " ") + p.Name);
                        foreach (var p in target.Parameters)
                            if (p.IsOptional) callArgs.Add("_has_" + FortranIdentifierHelper.UnescapeIdentifier(p.Name));

                        string callPrefix = target.IsFunction ? "return " : "";
                        string qualTarget = (!string.IsNullOrEmpty(target.OwnerClass) && !string.Equals(target.OwnerClass, modCsName, StringComparison.OrdinalIgnoreCase))
                            ? (target.OwnerNamespace + "." + target.OwnerClass + "." + target.Name)
                            : target.Name;
                        AppendIndented(sb, 2, "public static " + retType + " " + genCsName + "(" + BuildParameterSignature(target, null, specContext) + ") { " + callPrefix + qualTarget + "(" + string.Join(", ", callArgs) + "); }");
                    }
                }
            }

            foreach (var owner in specContext.VisibleTypeOwners.Values.Concat(specContext.VisibleVarOwners.Values))
            {
                if (owner != null && owner != modDef && !_ambiguousModuleClasses.Contains(owner.CSharpClassName))
                    extraImports.Add("using static " + owner.NamespaceName + "." + owner.CSharpClassName + ";");
            }

            sb.AppendLine("    }");
            sb.AppendLine();
        }

        private List<string> ExtractAndEmitDerivedTypes(
            StringBuilder sb,
            List<string> lines,
            string ownerModule,
            string ownerNamespace,
            Dictionary<string, DerivedTypeInfo> localTypeMap,
            int indentLevel,
            HashSet<string> emittedStructNames = null,
            SymbolContext resolveCtx = null)
        {
            var leftover = new List<string>();
            var parsedTypes = new List<DerivedTypeInfo>();
            int i = 0;
            while (i < lines.Count)
            {
                string line = lines[i].Trim();
                if (TryParseTypeStart(line, out string typeName, out string baseType))
                {
                    int endIdx = FindBlockEnd(lines, i, "TYPE");
                    bool prevIsRef = (localTypeMap.TryGetValue(typeName, out DerivedTypeInfo prevDt) && prevDt.IsReferenceType) ||
                                     _scalarRefDerivedTypes.Contains(typeName) ||
                                     _scalarRefDerivedTypes.Contains(FortranIdentifierHelper.SanitizeTypeOrNamespaceName(typeName));
                    var typeInfo = new DerivedTypeInfo
                    {
                        RawName = typeName,
                        Name = FortranIdentifierHelper.SanitizeTypeOrNamespaceName(typeName),
                        OwnerModule = ownerModule,
                        OwnerNamespace = ownerNamespace,
                        BaseTypeName = baseType,
                        IsReferenceType = prevIsRef
                    };

                    // Prepend base fields if EXTENDS(...)
                    if (!string.IsNullOrEmpty(baseType))
                    {
                        DerivedTypeInfo baseInfo = null;
                        if (!localTypeMap.TryGetValue(baseType, out baseInfo) && resolveCtx != null)
                            baseInfo = resolveCtx.ResolveType(baseType);
                        if (baseInfo == null)
                            baseInfo = ResolveDerivedTypeGlobal(baseType, null, resolveCtx != null ? resolveCtx.SourceFilePath : null);
                        if (baseInfo != null)
                        {
                            typeInfo.Fields.AddRange(baseInfo.Fields);
                            foreach (var tbp in baseInfo.TypeBoundProcedures)
                                typeInfo.TypeBoundProcedures[tbp.Key] = tbp.Value;
                        }
                    }

                    bool inContains = false;
                    foreach (string fl in lines.GetRange(i + 1, endIdx - i - 1))
                    {
                        string ft = fl.Trim();
                        if (string.IsNullOrEmpty(ft) || ft.StartsWith("//")) continue;
                        if (Regex.IsMatch(ft, @"^CONTAINS$", RegexOptions.IgnoreCase)) { inContains = true; continue; }
                        if (inContains)
                        {
                            Match tbpM = Regex.Match(ft, @"^PROCEDURE(?:\s*\([^)]*\))?(?:\s*,\s*(?:PASS(?:\([^)]*\))?|NOPASS|DEFERRED|NON_OVERRIDABLE|PUBLIC|PRIVATE))*\s*(?:::|\s)\s*([A-Za-z_][A-Za-z0-9_$]*)(?:\s*=>\s*([A-Za-z_][A-Za-z0-9_$]*))?$", RegexOptions.IgnoreCase);
                            if (tbpM.Success)
                            {
                                string bindName = tbpM.Groups[1].Value.Trim();
                                string tgtName = (tbpM.Groups[2].Success && !string.IsNullOrWhiteSpace(tbpM.Groups[2].Value)) ? tbpM.Groups[2].Value.Trim() : bindName;
                                typeInfo.TypeBoundProcedures[bindName] = tgtName;
                            }
                            continue;
                        }
                        if (Regex.IsMatch(ft, @"^(PRIVATE|PUBLIC|SEQUENCE|UNION|END\s*UNION|MAP|END\s*MAP)$", RegexOptions.IgnoreCase))
                            continue;
                        if (TryParseDeclaration(ft, out List<VariableInfo> parsedFields))
                        {
                            foreach (var pf in parsedFields)
                            {
                                if (string.Equals(pf.Name, typeInfo.Name, StringComparison.Ordinal))
                                    pf.Name = pf.Name + "_Field";
                                if (pf.IsDerivedType && !pf.IsArray && (pf.IsAllocatable || pf.IsPointer) && !string.IsNullOrEmpty(pf.CSharpType))
                                    _scalarRefDerivedTypes.Add(pf.CSharpType);
                                typeInfo.Fields.Add(pf);
                            }
                        }
                    }

                    localTypeMap[typeName] = typeInfo;
                    if (resolveCtx != null) resolveCtx.Types[typeName] = typeInfo;
                    RegisterGlobalType(typeInfo);
                    parsedTypes.Add(typeInfo);
                    i = endIdx + 1;
                    continue;
                }
                leftover.Add(lines[i]);
                i++;
            }

            foreach (var t in parsedTypes)
            {
                foreach (var f in t.Fields)
                {
                    CanonicalizeVariableWithContext(f, resolveCtx);
                }
            }
            foreach (var t in parsedTypes)
            {
                t.IsReferenceType = t.IsReferenceType ||
                    _scalarRefDerivedTypes.Contains(t.Name) ||
                    _scalarRefDerivedTypes.Contains(t.RawName ?? t.Name) ||
                    IsCyclicDerivedType(t, localTypeMap, resolveCtx);
                if (emittedStructNames == null || emittedStructNames.Add(t.Name))
                {
                    EmitStructDefinition(sb, t, indentLevel, resolveCtx);
                }
            }
            return leftover;
        }

        private void EmitStructDefinition(StringBuilder sb, DerivedTypeInfo typeInfo, int indent, SymbolContext resolveCtx = null)
        {
            var ctx = resolveCtx ?? CreateEmptyContext();
            string declKind = typeInfo.IsReferenceType ? "class " : "struct ";
            AppendIndented(sb, indent, "public " + declKind + typeInfo.Name);
            AppendIndented(sb, indent, "{");

            foreach (var f in typeInfo.Fields)
            {
                string fQualType = QualifyTypeForEmit(ctx, f.CSharpType, f.IsArray, f.Rank);
                AppendIndented(sb, indent + 1, "public " + fQualType + " " + f.Name + ";");
            }

            if (typeInfo.IsReferenceType)
            {
                sb.AppendLine();
                AppendIndented(sb, indent + 1, "public " + typeInfo.Name + "() { }");
            }

            if (typeInfo.Fields.Count > 0)
            {
                sb.AppendLine();
                var ctorParams = typeInfo.Fields.Select(f => QualifyTypeForEmit(ctx, f.CSharpType, f.IsArray, f.Rank) + " " + f.Name).ToList();
                AppendIndented(sb, indent + 1, "public " + typeInfo.Name + "(" + string.Join(", ", ctorParams) + ")");
                AppendIndented(sb, indent + 1, "{");
                foreach (var f in typeInfo.Fields) AppendIndented(sb, indent + 2, "this." + f.Name + " = " + f.Name + ";");
                AppendIndented(sb, indent + 1, "}");
                sb.AppendLine();
            }

            AppendIndented(sb, indent + 1, "public static " + typeInfo.Name + " CreateDefault()");
            AppendIndented(sb, indent + 1, "{");
            string initObj = typeInfo.IsReferenceType ? ("new " + typeInfo.Name + "()") : ("default(" + typeInfo.Name + ")");
            AppendIndented(sb, indent + 2, typeInfo.Name + " instance = " + initObj + ";");
            foreach (var f in typeInfo.Fields)
            {
                if (f.IsArray && !f.IsAllocatable && !f.IsPointer && !HasAssumedShapeDimension(f))
                    AppendIndented(sb, indent + 2, "instance." + f.Name + " = " + BuildArrayAllocationExpression(f, ctx) + ";");
                else if (!f.IsArray && f.CSharpType == "string" && f.CharLength > 0 && string.IsNullOrEmpty(f.InitialValue))
                    AppendIndented(sb, indent + 2, "instance." + f.Name + " = new string(' ', " + f.CharLength + ");");
                else if (!string.IsNullOrEmpty(f.InitialValue))
                {
                    string trimInit = f.InitialValue.Trim();
                    if (trimInit.Equals("NULL()", StringComparison.OrdinalIgnoreCase) || trimInit.Equals("NULL", StringComparison.OrdinalIgnoreCase))
                        continue;
                    ExprResult initRes = ParseExpr(f.InitialValue, ctx, f.CSharpType);
                    AppendIndented(sb, indent + 2, "instance." + f.Name + " = " + GetExprParser().CoerceScalarForAssignment(initRes, f.CSharpType) + ";");
                }
                else if (f.IsDerivedType && !f.IsArray && !f.IsPointer && !f.IsAllocatable && !f.IsProcedurePointer &&
                         !string.Equals(f.CSharpType, typeInfo.Name, StringComparison.OrdinalIgnoreCase))
                {
                    string fQualElem = QualifyTypeForEmit(ctx, f.CSharpType);
                    AppendIndented(sb, indent + 2, "instance." + f.Name + " = " + fQualElem + ".CreateDefault();");
                }
            }
            AppendIndented(sb, indent + 2, "return instance;");
            AppendIndented(sb, indent + 1, "}");

            if (typeInfo.TypeBoundProcedures != null && typeInfo.TypeBoundProcedures.Count > 0)
            {
                foreach (var kvp in typeInfo.TypeBoundProcedures)
                {
                    SubroutineSignature mSig = ctx.ResolveSubroutine(kvp.Value, out ModuleDefinition mOwner);
                    if (mSig == null) mSig = ResolveGlobalOrImportedSubroutine(kvp.Value, ctx, -1, null);
                    if (mSig == null || mSig.Parameters.Count == 0) continue;

                    string mCsName = FortranIdentifierHelper.SanitizeIdentifier(kvp.Key);
                    var fwdSig = new SubroutineSignature { Name = mCsName, Parameters = mSig.Parameters.Skip(1).ToList() };
                    string sigArgs = BuildParameterSignature(fwdSig, null, ctx);
                    string mRet = mSig.IsFunction
                        ? QualifyTypeForEmit(ctx, mSig.ReturnElementType ?? mSig.ReturnType, mSig.IsReturnArray, mSig.ReturnRank)
                        : "void";
                    var callArgs = new List<string>();
                    string p0Mod = mSig.Parameters[0].Modifier;
                    callArgs.Add((typeInfo.IsReferenceType ? string.Empty : (p0Mod == "ref" ? "ref " : (p0Mod == "out" ? "out " : string.Empty))) + "this");
                    for (int pi = 1; pi < mSig.Parameters.Count; pi++)
                    {
                        var mp = mSig.Parameters[pi];
                        callArgs.Add((string.IsNullOrEmpty(mp.Modifier) ? string.Empty : (mp.Modifier + " ")) + mp.Name);
                    }
                    foreach (var mp in fwdSig.Parameters)
                        if (mp.IsOptional) callArgs.Add("_has_" + FortranIdentifierHelper.UnescapeIdentifier(mp.Name));

                    string targetProc = mSig.Name;
                    if (mOwner != null) targetProc = mOwner.NamespaceName + "." + mOwner.CSharpClassName + "." + mSig.Name;
                    else if (!string.IsNullOrEmpty(mSig.OwnerModule))
                    {
                        ModuleDefinition om = ResolveModuleDefinition(mSig.OwnerModule, ctx.SourceFilePath, null);
                        targetProc = om != null ? (om.NamespaceName + "." + om.CSharpClassName + "." + mSig.Name) : (mSig.OwnerModule + "." + mSig.Name);
                    }
                    else if (!string.IsNullOrEmpty(ctx.CurrentClass))
                    {
                        targetProc = ctx.CurrentNamespace + "." + ctx.CurrentClass + "." + mSig.Name;
                    }
                    string retKw = mSig.IsFunction ? "return " : string.Empty;
                    AppendIndented(sb, indent + 1, "public " + mRet + " " + mCsName + "(" + sigArgs + ") { " + retKw + targetProc + "(" + string.Join(", ", callArgs) + "); }");
                }
            }

            AppendIndented(sb, indent, "}");
            sb.AppendLine();
        }

        private void EmitProgramUnit(StringBuilder sb, string className, string ns, List<string> body, string sourceFilePath, HashSet<string> extraImports, HashSet<string> emittedStructNames = null)
        {
            SplitInternalContains(body, out List<string> mainBody, out List<string> internalProcs);
            var localVars = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            SymbolContext context = BuildContext(sourceFilePath, ns, className, null, mainBody, localVars);

            var localTypes = new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
            List<string> remaining = ExtractAndEmitDerivedTypes(sb, mainBody, null, ns, localTypes, 2, emittedStructNames, context);
            foreach (var kvp in localTypes) context.Types[kvp.Key] = kvp.Value;

            sb.AppendLine("        public static void Main(string[] args)");
            sb.AppendLine("        {");

            Dictionary<string, VariableInfo> parsed = ScanSpecifications(remaining, context);
            foreach (var kvp in parsed) localVars[kvp.Key] = kvp.Value;
            CanonicalizeDeclaredVariables(localVars, context);
            List<string> cleanLines = StripInterfaceBlocks(remaining);

            RegisterInternalProcedures(internalProcs, context, null, ns, className, sourceFilePath);

            EmitProcedureBody(sb, cleanLines, internalProcs, 3, context, new HashSet<string>(StringComparer.OrdinalIgnoreCase), null, extraImports);
            sb.AppendLine("        }");
            EmitUnresolvedInterfaceStubs(sb, context);
            sb.AppendLine();
        }

        private void EmitSubroutine(
            StringBuilder sb,
            string header,
            List<string> body,
            string ownerModule,
            string ownerNamespace,
            string ownerClass,
            string sourceFilePath,
            bool isLocalFunction,
            HashSet<string> extraImports,
            SymbolContext parentContext = null,
            HashSet<string> emittedStructNames = null)
        {
            SplitInternalContains(body, out List<string> mainBody, out List<string> internalProcs);
            var localVars = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            SymbolContext context = BuildContext(sourceFilePath, ownerNamespace, ownerClass, ownerModule, mainBody, localVars, parentContext);

            var localTypes = new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
            List<string> remainingBody = isLocalFunction ? mainBody : ExtractAndEmitDerivedTypes(sb, mainBody, ownerModule, ownerNamespace, localTypes, 2, emittedStructNames, context);
            foreach (var kvp in localTypes)
            {
                context.Types[kvp.Key] = kvp.Value;
                context.VisibleTypeOwners.Remove(kvp.Key);
            }

            SubroutineSignature sig = ParseSubroutineSignature(header, remainingBody, ownerModule, ownerNamespace, ownerClass, sourceFilePath);
            Dictionary<string, VariableInfo> declared = ScanSpecifications(remainingBody, context, new HashSet<string>(sig.Parameters.Select(p => p.RawName ?? p.Name), StringComparer.OrdinalIgnoreCase));
            foreach (var kvp in declared) localVars[kvp.Key] = kvp.Value;
            List<string> cleanLines = StripInterfaceBlocks(remainingBody);

            var interopMap = BuildInteropPointerMap(cleanLines, localVars);
            foreach (var kvp in interopMap)
            {
                localVars.Remove(kvp.Key);
                context.SymbolAliases[kvp.Key] = kvp.Value.RawName ?? kvp.Value.Name;
            }

            ModuleDefinition ownerModDef = !string.IsNullOrEmpty(ownerModule) ? FindScannedModule(sourceFilePath, ownerModule) : null;
            CanonicalizeDeclaredVariables(localVars, context, ownerModDef);
            CanonicalizeSignatureInContext(sig, context, ownerModDef);
            if (isLocalFunction && parentContext != null)
            {
                ResolveLocalShadowCollisions(context, sig);
            }

            foreach (var p in sig.Parameters)
            {
                string pKey = p.RawName ?? p.Name;
                if (!string.IsNullOrEmpty(pKey))
                {
                    if (localVars.TryGetValue(pKey, out VariableInfo existLv))
                    {
                        if (p.IsExternalProc)
                        {
                            existLv.CSharpType = p.CSharpType;
                            existLv.IsProcedurePointer = true;
                        }
                    }
                    else
                    {
                        localVars[pKey] = new VariableInfo
                        {
                            RawName = pKey,
                            Name = p.Name,
                            CSharpType = p.ElementType ?? p.CSharpType,
                            IsArray = p.IsArray,
                            IsExternal = p.IsExternalProc,
                            IsProcedurePointer = p.IsExternalProc,
                            CharLength = p.CharLength,
                            Intent = p.Intent
                        };
                    }
                }
            }

            var paramSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in sig.Parameters)
            {
                paramSet.Add(p.RawName ?? p.Name);
                paramSet.Add(p.Name);
            }
            foreach (var kvp in interopMap)
            {
                paramSet.Add(kvp.Key);
                paramSet.Add(kvp.Value.RawName ?? kvp.Value.Name);
                paramSet.Add(kvp.Value.Name);
            }

            RegisterInternalProcedures(internalProcs, context, ownerModule, ownerNamespace, ownerClass, sourceFilePath);

            PruneForwardDeclaredExternalFuncs(cleanLines, context, paramSet, null);

            var entryPoints = new List<SubroutineSignature>();
            if (!isLocalFunction)
            {
                foreach (string cl in cleanLines)
                {
                    Match em = EntryStmtRegex.Match(cl.Trim());
                    if (!em.Success) continue;
                    string eRaw = em.Groups[1].Value.Trim();
                    string eParams = em.Groups[2].Success ? em.Groups[2].Value.Trim() : string.Empty;
                    SubroutineSignature eSig = ParseSubroutineSignature("SUBROUTINE " + eRaw + "(" + eParams + ")", remainingBody, ownerModule, ownerNamespace, ownerClass, sourceFilePath);
                    CanonicalizeSignatureInContext(eSig, context, ownerModDef);
                    entryPoints.Add(eSig);
                }
            }
            if (entryPoints.Count > 0)
            {
                EmitProcedureWithEntries(false, sb, sig, null, entryPoints, cleanLines, internalProcs, context, extraImports);
                return;
            }

            var capturedRefParams = !isLocalFunction
                ? sig.Parameters.Where(p => p.Modifier == "ref" || p.Modifier == "out").ToList()
                : new List<SubroutineParameter>();
            var capturedRefSet = new HashSet<string>(capturedRefParams.Select(p => p.RawName ?? p.Name), StringComparer.OrdinalIgnoreCase);

            string access = isLocalFunction ? "        " : "        public static ";
            int bodyIndent = isLocalFunction ? 4 : 3;
            sb.AppendLine(access + "void " + sig.Name + "(" + BuildParameterSignature(sig, capturedRefSet, context) + ")");
            sb.AppendLine("        {");

            foreach (var p in sig.Parameters)
            {
                string pQualType = QualifyTypeForEmit(context, p.ElementType ?? p.CSharpType, p.IsArray, p.Rank);
                if (capturedRefSet.Contains(p.RawName ?? p.Name))
                {
                    string initExpr;
                    if (p.Modifier == "out")
                    {
                        if (p.IsArray || p.IsAllocatableOrPointer) initExpr = "null";
                        else if (context.ResolveType(p.CSharpType) != null) initExpr = pQualType + ".CreateDefault()";
                        else if (p.CSharpType == "string" && p.CharLength > 0) initExpr = "new string(' ', " + p.CharLength + ")";
                        else initExpr = "default(" + pQualType + ")";
                    }
                    else
                    {
                        initExpr = "_arg_" + FortranIdentifierHelper.UnescapeIdentifier(p.Name);
                    }
                    AppendIndented(sb, bodyIndent, pQualType + " " + p.Name + " = " + initExpr + ";");
                }
                else if (p.Modifier == "out")
                {
                    if (p.IsArray || p.IsAllocatableOrPointer) AppendIndented(sb, bodyIndent, p.Name + " = null;");
                    else if (context.ResolveType(p.CSharpType) != null) AppendIndented(sb, bodyIndent, p.Name + " = " + pQualType + ".CreateDefault();");
                    else if (p.CSharpType == "string" && p.CharLength > 0) AppendIndented(sb, bodyIndent, p.Name + " = new string(' ', " + p.CharLength + ");");
                    else AppendIndented(sb, bodyIndent, p.Name + " = default(" + pQualType + ");");
                }
            }

            EmitProcedureBody(sb, cleanLines, internalProcs, bodyIndent, context, paramSet, null, extraImports, capturedRefParams);
            sb.AppendLine("        }");
            if (!isLocalFunction)
            {
                EmitUnresolvedInterfaceStubs(sb, context);
            }
            sb.AppendLine();
        }

        private void EmitFunction(
            StringBuilder sb,
            string header,
            List<string> body,
            string ownerModule,
            string ownerNamespace,
            string ownerClass,
            string sourceFilePath,
            bool isLocalFunction,
            HashSet<string> extraImports,
            SymbolContext parentContext = null,
            HashSet<string> emittedStructNames = null)
        {
            SplitInternalContains(body, out List<string> mainBody, out List<string> internalProcs);
            var localVars = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            SymbolContext context = BuildContext(sourceFilePath, ownerNamespace, ownerClass, ownerModule, mainBody, localVars, parentContext);

            var localTypes = new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
            List<string> remainingBody = isLocalFunction ? mainBody : ExtractAndEmitDerivedTypes(sb, mainBody, ownerModule, ownerNamespace, localTypes, 2, emittedStructNames, context);
            foreach (var kvp in localTypes)
            {
                context.Types[kvp.Key] = kvp.Value;
                context.VisibleTypeOwners.Remove(kvp.Key);
            }

            TryParseFunctionHeader(header, out string fnBaseType, out string fnKindSpec, out string rawName, out _, out string resultVarRaw);
            SubroutineSignature sig = ParseFunctionSignature(header, remainingBody, ownerModule, ownerNamespace, ownerClass, sourceFilePath);

            Dictionary<string, VariableInfo> declared = ScanSpecifications(remainingBody, context, new HashSet<string>(sig.Parameters.Select(p => p.RawName ?? p.Name), StringComparer.OrdinalIgnoreCase));
            foreach (var kvp in declared) localVars[kvp.Key] = kvp.Value;
            List<string> cleanLines = StripInterfaceBlocks(remainingBody);

            ModuleDefinition ownerModDef = !string.IsNullOrEmpty(ownerModule) ? FindScannedModule(sourceFilePath, ownerModule) : null;
            CanonicalizeDeclaredVariables(localVars, context, ownerModDef);
            CanonicalizeSignatureInContext(sig, context, ownerModDef);

            if (isLocalFunction && parentContext != null)
            {
                ResolveLocalShadowCollisions(context, sig);
            }

            foreach (var p in sig.Parameters)
            {
                string pKey = p.RawName ?? p.Name;
                if (!string.IsNullOrEmpty(pKey))
                {
                    if (localVars.TryGetValue(pKey, out VariableInfo existLv))
                    {
                        if (p.IsExternalProc)
                        {
                            existLv.CSharpType = p.CSharpType;
                            existLv.IsProcedurePointer = true;
                        }
                    }
                    else
                    {
                        localVars[pKey] = new VariableInfo
                        {
                            RawName = pKey,
                            Name = p.Name,
                            CSharpType = p.ElementType ?? p.CSharpType,
                            IsArray = p.IsArray,
                            IsExternal = p.IsExternalProc,
                            IsProcedurePointer = p.IsExternalProc,
                            CharLength = p.CharLength,
                            Intent = p.Intent
                        };
                    }
                }
            }

            // Use a non-colliding return variable name if RESULT wasn't distinct from function name
            bool distinctResultVar = !string.Equals(resultVarRaw, rawName, StringComparison.OrdinalIgnoreCase);
            string retCsVar = distinctResultVar
                ? FortranIdentifierHelper.SanitizeIdentifier(resultVarRaw)
                : ("_ret_" + FortranIdentifierHelper.UnescapeIdentifier(sig.Name));
            if (isLocalFunction && parentContext != null && parentContext.ContainsLocalOrParentCSharpName(retCsVar))
            {
                retCsVar = "_loc_" + FortranIdentifierHelper.UnescapeIdentifier(retCsVar);
            }
            VariableInfo retVarMapped = null;
            if (localVars.TryGetValue(resultVarRaw, out retVarMapped) && distinctResultVar)
            {
                retCsVar = retVarMapped.Name;
            }

            string hdrRetCharLenExpr = null;
            int hdrRetCharLen = sig.ReturnElementType == "string" ? ParseCharacterLength(fnKindSpec, out hdrRetCharLenExpr) : 0;
            bool hdrRetAssumedLen = sig.ReturnElementType == "string" && IsAssumedLengthSpec(fnKindSpec);

            context.FunctionResultFortranName = resultVarRaw;
            context.FunctionResultCSharpName = retCsVar;
            context.FunctionResultElementType = sig.ReturnElementType;
            context.FunctionResultVar = retVarMapped ?? new VariableInfo
            {
                RawName = resultVarRaw,
                Name = retCsVar,
                CSharpType = sig.ReturnElementType ?? "double",
                IsDerivedType = !string.IsNullOrEmpty(fnBaseType) && Regex.IsMatch(fnBaseType.Trim(), @"^(?:TYPE|CLASS)\b", RegexOptions.IgnoreCase),
                IsComplex = sig.ReturnElementType == "FortranComplex",
                IsArray = sig.IsReturnArray,
                CharLength = hdrRetCharLen,
                CharLengthExpr = hdrRetCharLenExpr,
                IsAssumedCharLength = hdrRetAssumedLen
            };

            var paramSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in sig.Parameters)
            {
                paramSet.Add(p.RawName ?? p.Name);
                paramSet.Add(p.Name);
            }
            paramSet.Add(resultVarRaw);

            RegisterInternalProcedures(internalProcs, context, ownerModule, ownerNamespace, ownerClass, sourceFilePath);

            PruneForwardDeclaredExternalFuncs(cleanLines, context, paramSet, resultVarRaw);

            var fnEntryPoints = new List<SubroutineSignature>();
            if (!isLocalFunction)
            {
                foreach (string cl in cleanLines)
                {
                    Match em = EntryStmtRegex.Match(cl.Trim());
                    if (!em.Success) continue;
                    string eRaw = em.Groups[1].Value.Trim();
                    string eParams = em.Groups[2].Success ? em.Groups[2].Value.Trim() : string.Empty;
                    SubroutineSignature eSig = ParseFunctionSignature("FUNCTION " + eRaw + "(" + eParams + ")", remainingBody, ownerModule, ownerNamespace, ownerClass, sourceFilePath);
                    CanonicalizeSignatureInContext(eSig, context, ownerModDef);
                    fnEntryPoints.Add(eSig);
                }
            }
            if (fnEntryPoints.Count > 0)
            {
                EmitProcedureWithEntries(true, sb, sig, retCsVar, fnEntryPoints, cleanLines, internalProcs, context, extraImports);
                return;
            }

            var capturedRefParams = !isLocalFunction
                ? sig.Parameters.Where(p => p.Modifier == "ref" || p.Modifier == "out").ToList()
                : new List<SubroutineParameter>();
            var capturedRefSet = new HashSet<string>(capturedRefParams.Select(p => p.RawName ?? p.Name), StringComparer.OrdinalIgnoreCase);

            string access = isLocalFunction ? "        " : "        public static ";
            int bodyIndent = isLocalFunction ? 4 : 3;
            string retQualType = QualifyTypeForEmit(context, sig.ReturnElementType ?? sig.ReturnType, sig.IsReturnArray, sig.ReturnRank);
            sb.AppendLine(access + retQualType + " " + sig.Name + "(" + BuildParameterSignature(sig, capturedRefSet, context) + ")");
            sb.AppendLine("        {");

            foreach (var p in sig.Parameters)
            {
                string pQualType = QualifyTypeForEmit(context, p.ElementType ?? p.CSharpType, p.IsArray, p.Rank);
                if (capturedRefSet.Contains(p.RawName ?? p.Name))
                {
                    string initExpr;
                    if (p.Modifier == "out")
                    {
                        if (p.IsArray || p.IsAllocatableOrPointer) initExpr = "null";
                        else if (context.ResolveType(p.CSharpType) != null) initExpr = pQualType + ".CreateDefault()";
                        else if (p.CSharpType == "string" && p.CharLength > 0) initExpr = "new string(' ', " + p.CharLength + ")";
                        else initExpr = "default(" + pQualType + ")";
                    }
                    else
                    {
                        initExpr = "_arg_" + FortranIdentifierHelper.UnescapeIdentifier(p.Name);
                    }
                    AppendIndented(sb, bodyIndent, pQualType + " " + p.Name + " = " + initExpr + ";");
                }
                else if (p.Modifier == "out")
                {
                    if (p.IsArray || p.IsAllocatableOrPointer) AppendIndented(sb, bodyIndent, p.Name + " = null;");
                    else if (context.ResolveType(p.CSharpType) != null) AppendIndented(sb, bodyIndent, p.Name + " = " + pQualType + ".CreateDefault();");
                    else if (p.CSharpType == "string" && p.CharLength > 0) AppendIndented(sb, bodyIndent, p.Name + " = new string(' ', " + p.CharLength + ");");
                    else AppendIndented(sb, bodyIndent, p.Name + " = default(" + pQualType + ");");
                }
            }

            string retVarDeclLine;
            if (sig.IsReturnArray && declared.TryGetValue(resultVarRaw, out VariableInfo retVarInfo) && !HasAssumedShapeDimension(retVarInfo))
            {
                retVarDeclLine = retQualType + " " + retCsVar + " = " + BuildArrayAllocationExpression(retVarInfo, context) + ";";
            }
            else if (context.ResolveType(sig.ReturnType) != null && !sig.IsReturnArray && (retVarMapped == null || (!retVarMapped.IsAllocatable && !retVarMapped.IsPointer)))
            {
                retVarDeclLine = retQualType + " " + retCsVar + " = " + retQualType + ".CreateDefault();";
            }
            else if (!sig.IsReturnArray && sig.ReturnType == "string" &&
                     ((declared.TryGetValue(resultVarRaw, out VariableInfo retStrInfo) && (retStrInfo.CharLength > 0 || (!retStrInfo.IsAssumedCharLength && !string.IsNullOrEmpty(retStrInfo.CharLengthExpr)))) ||
                      hdrRetCharLen > 0 || (!hdrRetAssumedLen && !string.IsNullOrEmpty(hdrRetCharLenExpr))))
            {
                int rLen = declared.TryGetValue(resultVarRaw, out retStrInfo) && retStrInfo.CharLength > 0 ? retStrInfo.CharLength : hdrRetCharLen;
                string rLenExpr = declared.TryGetValue(resultVarRaw, out retStrInfo) && !string.IsNullOrEmpty(retStrInfo.CharLengthExpr) ? retStrInfo.CharLengthExpr : hdrRetCharLenExpr;
                string lenExpr = rLen > 0 ? rLen.ToString() : Expr(rLenExpr, context, "int");
                if (string.IsNullOrWhiteSpace(lenExpr)) lenExpr = "0";
                retVarDeclLine = "string " + retCsVar + " = new string(' ', " + lenExpr + ");";
            }
            else
            {
                retVarDeclLine = retQualType + " " + retCsVar + " = default(" + retQualType + ");";
            }

            EmitProcedureBody(sb, cleanLines, internalProcs, bodyIndent, context, paramSet, retCsVar, extraImports, capturedRefParams, retVarDeclLine);
            if (internalProcs.Count == 0)
            {
                AppendIndented(sb, bodyIndent, "return " + retCsVar + ";");
            }
            sb.AppendLine("        }");
            if (!isLocalFunction)
            {
                EmitUnresolvedInterfaceStubs(sb, context);
            }
            sb.AppendLine();
        }

        private void ResolveLocalShadowCollisions(SymbolContext context, SubroutineSignature sig)
        {
            if (context == null || context.ParentContext == null) return;
            var usedLocalCs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in context.LocalVars.Values.Where(x => x.IsConst).Concat(context.LocalVars.Values.Where(x => !x.IsConst)))
            {
                string unesc = FortranIdentifierHelper.UnescapeIdentifier(v.Name);
                if (context.ParentContext.ContainsLocalOrParentCSharpName(unesc) ||
                    string.Equals(unesc, "args", StringComparison.OrdinalIgnoreCase) ||
                    !usedLocalCs.Add(unesc))
                {
                    string cand = "_loc_" + unesc;
                    int suffix = 2;
                    while (context.ParentContext.ContainsLocalOrParentCSharpName(cand) || usedLocalCs.Contains(cand))
                    {
                        cand = "_loc_" + unesc + "_" + (suffix++);
                    }
                    v.Name = cand;
                    usedLocalCs.Add(cand);
                    if (sig != null)
                    {
                        foreach (var p in sig.Parameters)
                        {
                            if (string.Equals(p.RawName ?? p.Name, v.RawName ?? v.Name, StringComparison.OrdinalIgnoreCase))
                                p.Name = cand;
                        }
                    }
                }
            }
        }

        private void RegisterInternalProcedures(
            List<string> internalProcs,
            SymbolContext parentContext,
            string ownerModule,
            string ownerNamespace,
            string ownerClass,
            string sourceFilePath)
        {
            if (internalProcs == null || internalProcs.Count == 0) return;
            int idx = 0;
            while (idx < internalProcs.Count)
            {
                string line = internalProcs[idx].Trim();
                if (TryParseSubroutineHeader(line, out _, out _))
                {
                    int endIdx = FindBlockEnd(internalProcs, idx, "SUBROUTINE");
                    SubroutineSignature sig = ParseSubroutineSignature(line, internalProcs.GetRange(idx + 1, endIdx - idx - 1), null, ownerNamespace, null, sourceFilePath);
                    parentContext.VisibleSubroutines[sig.RawName ?? sig.Name] = sig;
                    idx = endIdx + 1;
                    continue;
                }
                if (TryParseFunctionHeader(line, out _, out _, out _, out _, out _))
                {
                    int endIdx = FindBlockEnd(internalProcs, idx, "FUNCTION");
                    SubroutineSignature sig = ParseFunctionSignature(line, internalProcs.GetRange(idx + 1, endIdx - idx - 1), null, ownerNamespace, null, sourceFilePath);
                    parentContext.VisibleSubroutines[sig.RawName ?? sig.Name] = sig;
                    idx = endIdx + 1;
                    continue;
                }
                idx++;
            }
        }

        private string BuildParameterSignature(SubroutineSignature sig, HashSet<string> capturedRefSet = null, SymbolContext ctx = null)
        {
            var parts = new List<string>();
            foreach (var p in sig.Parameters)
            {
                string pName = (capturedRefSet != null && capturedRefSet.Contains(p.RawName ?? p.Name))
                    ? ("_arg_" + FortranIdentifierHelper.UnescapeIdentifier(p.Name))
                    : p.Name;
                string pQualType = QualifyTypeForEmit(ctx, p.ElementType ?? p.CSharpType, p.IsArray, p.Rank);
                parts.Add((string.IsNullOrEmpty(p.Modifier) ? "" : p.Modifier + " ") + pQualType + " " + pName);
            }
            foreach (var p in sig.Parameters)
            {
                if (p.IsOptional)
                {
                    parts.Add("bool _has_" + FortranIdentifierHelper.UnescapeIdentifier(p.Name) + " = true");
                }
            }
            return string.Join(", ", parts);
        }

        private void PruneForwardDeclaredExternalFuncs(List<string> lines, SymbolContext context, HashSet<string> paramSet, string functionResultVar)
        {
            var toRemove = new List<string>();
            foreach (var kvp in context.LocalVars)
            {
                VariableInfo v = kvp.Value;
                string key = v.RawName ?? kvp.Key;
                if (v.IsArray || v.IsDerivedType || v.IsConst || v.IsCommon || v.IsSave || v.IsProcedurePointer || !string.IsNullOrEmpty(v.InitialValue))
                    continue;
                if (paramSet.Contains(key) || paramSet.Contains(v.Name))
                    continue;
                if (!string.IsNullOrEmpty(functionResultVar) && string.Equals(key, functionResultVar, StringComparison.OrdinalIgnoreCase))
                    continue;

                bool knownProc = context.ResolveSubroutine(key) != null || ResolveGlobalOrImportedSubroutine(key, context, -1, null) != null;
                if (v.CSharpType == "string" && !v.IsExternal && !knownProc)
                    continue;
                if (!knownProc && !v.IsExternal) continue;

                Regex callPat = new Regex(@"(?:CALL\s+" + Regex.Escape(key) + @"\b|(?<![A-Za-z0-9_$%.])\b" + Regex.Escape(key) + @"\s*\([^:]*\)(?!\s*=))", RegexOptions.IgnoreCase);
                Regex assignPat = new Regex(@"^\s*(?:\d+\s+)?(?:" + Regex.Escape(key) + @")\s*(?:\([^)]*\))?\s*=", RegexOptions.IgnoreCase);
                Regex slicePat = new Regex(@"(?<![A-Za-z0-9_$%.])\b" + Regex.Escape(key) + @"\s*\([^)]*:[^)]*\)", RegexOptions.IgnoreCase);
                bool usedAsCall = false;
                bool assignedScalar = false;
                bool usedAsSlice = false;
                foreach (string raw in lines)
                {
                    string t = raw.Trim();
                    if (string.IsNullOrEmpty(t) || t.StartsWith("//") || TryParseDeclaration(t, out _)) continue;
                    if (callPat.IsMatch(t)) usedAsCall = true;
                    if (assignPat.IsMatch(t) && !t.Contains("==")) assignedScalar = true;
                    if (v.CSharpType == "string" && slicePat.IsMatch(t)) usedAsSlice = true;
                }
                if (usedAsCall && !assignedScalar && !usedAsSlice) toRemove.Add(kvp.Key);
            }

            foreach (string rk in toRemove)
            {
                if (context.LocalVars.TryGetValue(rk, out VariableInfo rv) && rv.IsExternal)
                    context.CrayPointerProcs.Add(rv.RawName ?? rk);
                context.LocalVars.Remove(rk);
            }
        }

        private void EmitProcedureWithEntries(
            bool isFunction,
            StringBuilder sb,
            SubroutineSignature primarySig,
            string retCsVar,
            List<SubroutineSignature> entrySigs,
            List<string> lines,
            List<string> internalProcs,
            SymbolContext context,
            HashSet<string> extraImports)
        {
            if (!context.EffectiveHasImplicitNone) AutoDiscoverImplicitVariables(lines, context);

            var dataVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in lines)
            {
                Match dm = DataStmtRegex.Match(raw.Trim());
                if (!dm.Success || FortranExpressionParser.FindAssignmentEquals(raw.Trim()) >= 0) continue;
                string cl = dm.Groups[1].Value;
                int p = 0;
                while (p < cl.Length)
                {
                    while (p < cl.Length && (char.IsWhiteSpace(cl[p]) || cl[p] == ',')) p++;
                    int s1 = FindTopLevelSlash(cl, p);
                    if (s1 < 0) break;
                    foreach (string tgt in FortranExpressionParser.SplitTopLevel(cl.Substring(p, s1 - p), ','))
                    {
                        string tr = tgt.Trim();
                        int op = tr.IndexOf('(');
                        if (op > 0) tr = tr.Substring(0, op).Trim();
                        if (!string.IsNullOrEmpty(tr)) dataVars.Add(tr);
                    }
                    int s2 = FindTopLevelSlash(cl, s1 + 1);
                    if (s2 < 0) break;
                    p = s2 + 1;
                }
            }

            var allSigs = new List<SubroutineSignature> { primarySig };
            allSigs.AddRange(entrySigs);

            var unionParams = new List<SubroutineParameter>();
            var unionParamKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in allSigs)
            {
                foreach (var p in s.Parameters)
                {
                    string pk = p.RawName ?? p.Name;
                    if (unionParamKeys.Add(pk))
                    {
                        unionParams.Add(new SubroutineParameter
                        {
                            RawName = p.RawName,
                            Name = p.Name,
                            CSharpType = p.CSharpType,
                            ElementType = p.ElementType,
                            Modifier = (p.Modifier == "out" || (!p.IsArray && !p.IsExternalProc && !string.Equals(p.Intent, "IN", StringComparison.OrdinalIgnoreCase))) ? "ref" : p.Modifier,
                            IsArray = p.IsArray,
                            Rank = p.Rank,
                            IsOptional = false,
                            IsExternalProc = p.IsExternalProc,
                            IsAllocatableOrPointer = p.IsAllocatableOrPointer,
                            Intent = p.Intent,
                            CharLength = p.CharLength
                        });
                    }
                }
            }

            // Hoist SAVE and DATA locals to static fields WITHOUT inline array initializers (initialized once inside _impl_ after local consts)
            var hoistedSaveKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var hoistedSaveVars = new List<VariableInfo>();
            foreach (var kvp in context.LocalVars.ToList())
            {
                VariableInfo v = kvp.Value;
                string vKey = v.RawName ?? kvp.Key;
                if (v.IsConst || v.IsCommon || v.IsExternal || unionParamKeys.Contains(vKey)) continue;
                if (!string.IsNullOrEmpty(retCsVar) && (string.Equals(v.Name, retCsVar, StringComparison.OrdinalIgnoreCase) || string.Equals(vKey, primarySig.RawName ?? primarySig.Name, StringComparison.OrdinalIgnoreCase))) continue;
                if (!v.IsSave && !dataVars.Contains(vKey)) continue;
                string origName = v.Name;
                v.Name = "_save_" + FortranIdentifierHelper.UnescapeIdentifier(primarySig.Name) + "_" + FortranIdentifierHelper.UnescapeIdentifier(origName);
                hoistedSaveKeys.Add(vKey);
                hoistedSaveVars.Add(v);
                string fieldType = QualifyTypeForEmit(context, v.CSharpType, v.IsArray, v.Rank);
                AppendIndented(sb, 2, "private static " + fieldType + " " + v.Name + ";");
            }
            string initFlagName = "_entryInit_" + FortranIdentifierHelper.UnescapeIdentifier(primarySig.Name);
            bool needOnceInit = hoistedSaveVars.Count > 0 || dataVars.Count > 0;
            if (needOnceInit) AppendIndented(sb, 2, "private static bool " + initFlagName + ";");
            sb.AppendLine();

            string retQualType = isFunction
                ? QualifyTypeForEmit(context, primarySig.ReturnElementType ?? primarySig.ReturnType, primarySig.IsReturnArray, primarySig.ReturnRank)
                : "void";
            string implName = "_impl_" + FortranIdentifierHelper.UnescapeIdentifier(primarySig.Name);
            var implParamDecls = new List<string> { "int _entryIdx" };
            foreach (var up in unionParams)
            {
                string qt = QualifyTypeForEmit(context, up.ElementType ?? up.CSharpType, up.IsArray, up.Rank);
                implParamDecls.Add((string.IsNullOrEmpty(up.Modifier) ? "" : up.Modifier + " ") + qt + " " + up.Name);
            }
            AppendIndented(sb, 2, "private static " + retQualType + " " + implName + "(" + string.Join(", ", implParamDecls) + ")");
            AppendIndented(sb, 2, "{");

            var declaredEmitted = new HashSet<string>(unionParamKeys, StringComparer.OrdinalIgnoreCase);
            foreach (string hk in hoistedSaveKeys) declaredEmitted.Add(hk);
            if (isFunction && !string.IsNullOrEmpty(retCsVar))
            {
                declaredEmitted.Add(retCsVar);
                string primKey = primarySig.RawName ?? primarySig.Name;
                declaredEmitted.Add(primKey);
                string retElType = primarySig.ReturnElementType ?? primarySig.ReturnType;
                context.LocalVars[primKey] = new VariableInfo { RawName = primKey, Name = retCsVar, CSharpType = retElType, IsArray = primarySig.IsReturnArray };
                foreach (var es in entrySigs)
                {
                    string ek = es.RawName ?? es.Name;
                    if (!string.IsNullOrEmpty(ek))
                    {
                        declaredEmitted.Add(ek);
                        context.SymbolAliases[ek] = primKey;
                        context.LocalVars[ek] = new VariableInfo { RawName = ek, Name = retCsVar, CSharpType = retElType, IsArray = primarySig.IsReturnArray };
                    }
                }
                AppendIndented(sb, 3, retQualType + " " + retCsVar + " = default(" + retQualType + ");");
            }

            foreach (var v in context.LocalVars.Values.Where(x => x.IsConst).Concat(context.LocalVars.Values.Where(x => !x.IsConst)))
            {
                if (v.IsCommon || v.IsExternal) continue;
                string key = v.RawName ?? v.Name;
                if (declaredEmitted.Contains(key) || declaredEmitted.Contains(v.Name)) continue;
                declaredEmitted.Add(key);
                declaredEmitted.Add(v.Name);
                EmitVariableDeclaration(sb, 3, v, context, false);
            }

            if (needOnceInit)
            {
                var onceStmts = new List<string>();
                foreach (var sv in hoistedSaveVars)
                {
                    if (sv.IsArray && !sv.IsAllocatable && !sv.IsPointer && !HasAssumedShapeDimension(sv))
                        onceStmts.Add(sv.Name + " = " + BuildArrayAllocationExpression(sv, context) + ";");
                    else if (sv.CSharpType == "string" && sv.CharLength > 0 && !sv.IsArray)
                        onceStmts.Add(sv.Name + " = new string(' ', " + sv.CharLength + ");");
                    else if (!string.IsNullOrEmpty(sv.InitialValue) && !sv.IsArray)
                    {
                        ExprResult ir = ParseExpr(sv.InitialValue, context, sv.CSharpType);
                        onceStmts.Add(sv.Name + " = " + GetExprParser().CoerceScalarForAssignment(ir, sv.CSharpType) + ";");
                    }
                    else if (sv.IsDerivedType && !sv.IsArray && !sv.IsPointer && !sv.IsAllocatable)
                        onceStmts.Add(sv.Name + " = " + QualifyTypeForEmit(context, sv.CSharpType) + ".CreateDefault();");
                }
                foreach (string raw in lines)
                {
                    Match dm = DataStmtRegex.Match(raw.Trim());
                    if (dm.Success && FortranExpressionParser.FindAssignmentEquals(raw.Trim()) < 0)
                        onceStmts.AddRange(BuildDataInitStatements(dm.Groups[1].Value, context));
                }
                if (onceStmts.Count > 0)
                {
                    AppendIndented(sb, 3, "if (!" + initFlagName + ")");
                    AppendIndented(sb, 3, "{");
                    AppendIndented(sb, 4, initFlagName + " = true;");
                    foreach (string os in onceStmts) AppendIndented(sb, 4, os);
                    AppendIndented(sb, 3, "}");
                }
            }

            for (int ei = 0; ei < entrySigs.Count; ei++)
            {
                AppendIndented(sb, 3, "if (_entryIdx == " + (ei + 1) + ") goto _lbl_entry_" + FortranIdentifierHelper.UnescapeIdentifier(entrySigs[ei].Name) + ";");
            }
            EmitExecutableLines(sb, lines, 3, context, isFunction ? retCsVar : null);
            if (isFunction) AppendIndented(sb, 3, "return " + retCsVar + ";");
            AppendIndented(sb, 2, "}");
            sb.AppendLine();

            for (int si = 0; si < allSigs.Count; si++)
            {
                SubroutineSignature ws = allSigs[si];
                string wRet = ws.IsFunction
                    ? QualifyTypeForEmit(context, ws.ReturnElementType ?? ws.ReturnType, ws.IsReturnArray, ws.ReturnRank)
                    : "void";
                AppendIndented(sb, 2, "public static " + wRet + " " + ws.Name + "(" + BuildParameterSignature(ws, null, context) + ")");
                AppendIndented(sb, 2, "{");
                var wrapperParamMap = ws.Parameters.ToDictionary(p => p.RawName ?? p.Name, p => p, StringComparer.OrdinalIgnoreCase);
                foreach (var p in ws.Parameters)
                {
                    if (p.Modifier == "out")
                    {
                        string qt = QualifyTypeForEmit(context, p.ElementType ?? p.CSharpType, p.IsArray, p.Rank);
                        AppendIndented(sb, 3, p.Name + " = " + (p.IsArray ? "null" : ("default(" + qt + ")")) + ";");
                    }
                }
                var callArgs = new List<string> { si.ToString() };
                foreach (var up in unionParams)
                {
                    string uKey = up.RawName ?? up.Name;
                    if (wrapperParamMap.TryGetValue(uKey, out SubroutineParameter wp))
                    {
                        if (string.IsNullOrEmpty(wp.Modifier) && !string.IsNullOrEmpty(up.Modifier))
                        {
                            string qt = QualifyTypeForEmit(context, up.ElementType ?? up.CSharpType, up.IsArray, up.Rank);
                            string tmp = "_et" + (_tempVarCounter++);
                            AppendIndented(sb, 3, qt + " " + tmp + " = " + wp.Name + ";");
                            callArgs.Add("ref " + tmp);
                        }
                        else
                        {
                            callArgs.Add((string.IsNullOrEmpty(up.Modifier) ? "" : up.Modifier + " ") + wp.Name);
                        }
                    }
                    else
                    {
                        string qt = QualifyTypeForEmit(context, up.ElementType ?? up.CSharpType, up.IsArray, up.Rank);
                        string tmp = "_et" + (_tempVarCounter++);
                        AppendIndented(sb, 3, qt + " " + tmp + " = " + (up.IsArray ? "null" : ("default(" + qt + ")")) + ";");
                        callArgs.Add((string.IsNullOrEmpty(up.Modifier) ? "" : up.Modifier + " ") + tmp);
                    }
                }
                string callExpr = implName + "(" + string.Join(", ", callArgs) + ")";
                if (ws.IsFunction)
                {
                    string castPrefix = (wRet != retQualType) ? ("(" + wRet + ")(") : string.Empty;
                    string castSuffix = (wRet != retQualType) ? ")" : string.Empty;
                    AppendIndented(sb, 3, "return " + castPrefix + callExpr + castSuffix + ";");
                }
                else
                {
                    AppendIndented(sb, 3, callExpr + ";");
                }
                AppendIndented(sb, 2, "}");
                sb.AppendLine();
            }
        }

        private void EmitProcedureBody(
            StringBuilder sb,
            List<string> lines,
            List<string> internalProcs,
            int indentLevel,
            SymbolContext context,
            HashSet<string> skipDeclarationNames,
            string functionResultVar,
            HashSet<string> extraImports,
            List<SubroutineParameter> capturedRefParams = null,
            string retVarDeclLine = null)
        {
            // Check if ENTRY statements exist — if so, hoist ENTRY info or emit normal body with entry comments
            var declaredEmitted = new HashSet<string>(skipDeclarationNames, StringComparer.OrdinalIgnoreCase);

            // Auto-declare implicit variables if IMPLICIT NONE wasn't specified
            if (!context.EffectiveHasImplicitNone)
            {
                AutoDiscoverImplicitVariables(lines, context);
            }

            // Emit all declared local variables cleanly at top of procedure (constants BEFORE array dims that reference them, CS0841)
            var dataInits = new List<string>();
            var orderedLocals = SortLocalVariablesByDependency(context.LocalVars.Values);
            foreach (var v in orderedLocals)
            {
                if (v.IsCommon || v.IsExternal) continue;
                string key = v.RawName ?? v.Name;
                if (declaredEmitted.Contains(key) || declaredEmitted.Contains(v.Name)) continue;
                declaredEmitted.Add(key);
                declaredEmitted.Add(v.Name);
                EmitVariableDeclaration(sb, indentLevel, v, context, false);
            }

            if (!string.IsNullOrEmpty(retVarDeclLine)) AppendIndented(sb, indentLevel, retVarDeclLine);
            bool hasTryFinally = capturedRefParams != null && capturedRefParams.Count > 0;
            int execIndent = hasTryFinally ? indentLevel + 1 : indentLevel;
            if (hasTryFinally)
            {
                AppendIndented(sb, indentLevel, "try");
                AppendIndented(sb, indentLevel, "{");
            }

            // Emit DATA statement initializations
            foreach (string raw in lines)
            {
                Match dm = DataStmtRegex.Match(raw.Trim());
                if (dm.Success && FortranExpressionParser.FindAssignmentEquals(raw.Trim()) < 0)
                {
                    dataInits.AddRange(BuildDataInitStatements(dm.Groups[1].Value, context));
                }
            }
            foreach (string di in dataInits)
            {
                AppendIndented(sb, execIndent, di);
            }

            EmitExecutableLines(sb, lines, execIndent, context, functionResultVar);

            if (hasTryFinally)
            {
                AppendIndented(sb, indentLevel, "}");
                AppendIndented(sb, indentLevel, "finally");
                AppendIndented(sb, indentLevel, "{");
                foreach (var cp in capturedRefParams)
                {
                    AppendIndented(sb, indentLevel + 1, "_arg_" + FortranIdentifierHelper.UnescapeIdentifier(cp.Name) + " = " + cp.Name + ";");
                }
                AppendIndented(sb, indentLevel, "}");
            }

            // Emit internal CONTAINS local functions after a return guard if needed
            if (internalProcs != null && internalProcs.Count > 0)
            {
                if (string.IsNullOrEmpty(functionResultVar))
                    AppendIndented(sb, indentLevel, "return;");
                else
                    AppendIndented(sb, indentLevel, "return " + functionResultVar + ";");

                int idx = 0;
                while (idx < internalProcs.Count)
                {
                    string line = internalProcs[idx].Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith("//")) { idx++; continue; }
                    if (TryParseSubroutineHeader(line, out _, out _))
                    {
                        int endIdx = FindBlockEnd(internalProcs, idx, "SUBROUTINE");
                        EmitSubroutine(sb, line, internalProcs.GetRange(idx + 1, endIdx - idx - 1), null, context.CurrentNamespace, context.CurrentClass, context.SourceFilePath, true, extraImports, context);
                        idx = endIdx + 1;
                        continue;
                    }
                    if (TryParseFunctionHeader(line, out _, out _, out _, out _, out _))
                    {
                        int endIdx = FindBlockEnd(internalProcs, idx, "FUNCTION");
                        EmitFunction(sb, line, internalProcs.GetRange(idx + 1, endIdx - idx - 1), null, context.CurrentNamespace, context.CurrentClass, context.SourceFilePath, true, extraImports, context);
                        idx = endIdx + 1;
                        continue;
                    }
                    idx++;
                }
            }

            foreach (string nsCls in context.ReferencedExternalClasses)
            {
                int sep = nsCls.IndexOf("::", StringComparison.Ordinal);
                if (sep > 0)
                {
                    string cls = nsCls.Substring(sep + 2);
                    if (!_ambiguousModuleClasses.Contains(cls))
                        extraImports.Add("using static " + nsCls.Substring(0, sep) + "." + cls + ";");
                }
            }
            foreach (string modName in context.ReferencedExternalModules)
            {
                ModuleDefinition md = ResolveModuleDefinition(modName, context.SourceFilePath, null);
                if (md != null && !_ambiguousModuleClasses.Contains(md.CSharpClassName))
                {
                    extraImports.Add("using static " + md.NamespaceName + "." + md.CSharpClassName + ";");
                }
            }
            foreach (var owner in context.VisibleTypeOwners.Values.Concat(context.VisibleVarOwners.Values).Concat(context.VisibleSubroutineOwners.Values))
            {
                if (owner != null && !string.Equals(owner.Name, context.CurrentModule, StringComparison.OrdinalIgnoreCase) && !_ambiguousModuleClasses.Contains(owner.CSharpClassName))
                    extraImports.Add("using static " + owner.NamespaceName + "." + owner.CSharpClassName + ";");
            }
        }

        private void AutoDiscoverImplicitVariables(List<string> lines, SymbolContext context)
        {
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//")) continue;
                bool isTopLevelAssign = FortranExpressionParser.FindAssignmentEquals(line) > 0;
                if (DataStmtRegex.IsMatch(line) && !isTopLevelAssign)
                {
                    Match dm = DataStmtRegex.Match(line);
                    string cl = dm.Groups[1].Value;
                    int p = 0;
                    while (p < cl.Length)
                    {
                        while (p < cl.Length && (char.IsWhiteSpace(cl[p]) || cl[p] == ',')) p++;
                        int s1 = FindTopLevelSlash(cl, p);
                        if (s1 < 0) break;
                        foreach (string tgt in FortranExpressionParser.SplitTopLevel(cl.Substring(p, s1 - p), ','))
                        {
                            string id = tgt.Trim();
                            if (Regex.IsMatch(id, @"^[A-Za-z_][A-Za-z0-9_$]*$")) EnsureImplicitScalar(id, null, context);
                        }
                        int s2 = FindTopLevelSlash(cl, s1 + 1);
                        if (s2 < 0) break;
                        p = s2 + 1;
                    }
                    continue;
                }
                if (TryParseDeclaration(line, out _) ||
                    ParameterStmtRegex.IsMatch(line) ||
                    Regex.IsMatch(line, @"^POINTER\s*\(\s*[A-Za-z_$][A-Za-z0-9_$]*\s*,\s*[A-Za-z_$][A-Za-z0-9_$]*\s*\)$", RegexOptions.IgnoreCase) ||
                    (!isTopLevelAssign &&
                     (ImplicitStmtRegex.IsMatch(line) ||
                      StandaloneAttrRegex.IsMatch(line) ||
                      DimensionStmtRegex.IsMatch(line) ||
                      EquivalenceStmtRegex.IsMatch(line) ||
                      CommonStmtRegex.IsMatch(line))) ||
                    Regex.IsMatch(line, @"^END(?:\s+(?:PROGRAM|SUBROUTINE|FUNCTION|MODULE|INTERFACE)(?:\s+[A-Za-z_][A-Za-z0-9_$]*)?)?$", RegexOptions.IgnoreCase))
                    continue;

                Match labelM = NumericLabelRegex.Match(line);
                if (labelM.Success) line = labelM.Groups[2].Value.Trim();

                if (TrySplitSingleLineIf(line, out string sCond, out string singleIfBody))
                {
                    DiscoverImplicitReadIdentifiers(sCond, context);
                    line = singleIfBody.Trim();
                }

                Match doLM = DoLabelLoopRegex.Match(line);
                if (doLM.Success) EnsureImplicitScalar(doLM.Groups[3].Value, "int", context);

                Match doM = DoLoopRegex.Match(line);
                if (doM.Success) EnsureImplicitScalar(doM.Groups[2].Value, null, context);

                int eqIdx = FortranExpressionParser.FindAssignmentEquals(line);
                if (eqIdx > 0)
                {
                    string lhs = line.Substring(0, eqIdx).Trim();
                    Match idM = Regex.Match(lhs, @"^([A-Za-z_][A-Za-z0-9_$]*)$");
                    if (idM.Success) EnsureImplicitScalar(idM.Groups[1].Value, null, context);
                }

                if (TryParseCallStatement(line, out _, out string callArgsRaw) && !string.IsNullOrEmpty(callArgsRaw))
                {
                    foreach (RawSubArg ra in ParseRawSubArgs(callArgsRaw))
                    {
                        string t = ra.ValueText.Trim();
                        if (Regex.IsMatch(t, @"^[A-Za-z_][A-Za-z0-9_$]*$") &&
                            context.ResolveVar(t) == null &&
                            context.ResolveSubroutine(t) == null &&
                            ResolveGlobalOrImportedSubroutine(t, context) == null)
                        {
                            EnsureImplicitScalar(t, null, context);
                        }
                    }
                }

                // Discover implicit UNIT / IOSTAT / READ target scalars
                foreach (string ioKw in new[] { "OPEN", "CLOSE", "INQUIRE", "WRITE", "READ" })
                {
                    if (TryExtractKeywordControlStatement(line, ioKw, out string ioCtrl, out string ioPayload))
                    {
                        var ioSpecs = ParseIoSpecifiers(ioCtrl);
                        string unitRaw = GetIoSpecifier(ioSpecs, "UNIT", 0);
                        if (!string.IsNullOrEmpty(unitRaw) && Regex.IsMatch(unitRaw.Trim(), @"^[A-Za-z_][A-Za-z0-9_$]*$"))
                            EnsureImplicitScalar(unitRaw.Trim(), "int", context);
                        string iosRaw = GetIoSpecifier(ioSpecs, "IOSTAT", -1);
                        if (!string.IsNullOrEmpty(iosRaw) && Regex.IsMatch(iosRaw.Trim(), @"^[A-Za-z_][A-Za-z0-9_$]*$"))
                            EnsureImplicitScalar(iosRaw.Trim(), "int", context);
                        if (ioKw == "READ" && !string.IsNullOrWhiteSpace(ioPayload))
                        {
                            foreach (string rt in FortranExpressionParser.SplitTopLevel(ioPayload, ','))
                            {
                                string rtt = rt.Trim();
                                if (Regex.IsMatch(rtt, @"^[A-Za-z_][A-Za-z0-9_$]*$")) EnsureImplicitScalar(rtt, null, context);
                            }
                        }
                        break;
                    }
                }

                Match ifCondM = IfThenRegex.Match(line);
                if (ifCondM.Success) { DiscoverImplicitReadIdentifiers(ifCondM.Groups[2].Value, context); continue; }
                Match elifCondM = ElseIfRegex.Match(line);
                if (elifCondM.Success) { DiscoverImplicitReadIdentifiers(elifCondM.Groups[1].Value, context); continue; }
                Match dwCondM = DoWhileRegex.Match(line);
                if (dwCondM.Success) { DiscoverImplicitReadIdentifiers(dwCondM.Groups[2].Value, context); continue; }
                Match scCondM = SelectCaseRegex.Match(line);
                if (scCondM.Success) { DiscoverImplicitReadIdentifiers(scCondM.Groups[2].Value, context); continue; }
                if (eqIdx > 0) DiscoverImplicitReadIdentifiers(line.Substring(eqIdx + 1), context);
                if (TryExtractKeywordControlStatement(line, "WRITE", out _, out string wPayload) && !string.IsNullOrWhiteSpace(wPayload))
                    DiscoverImplicitReadIdentifiers(wPayload, context);
                Match prM = PrintStmtRegex.Match(line);
                if (prM.Success && prM.Groups[2].Success) DiscoverImplicitReadIdentifiers(prM.Groups[2].Value, context);
            }
        }

        private static readonly HashSet<string> FortranNonVarKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "IF", "THEN", "ELSE", "ELSEIF", "END", "ENDIF", "DO", "ENDDO", "WHILE",
            "SELECT", "CASE", "DEFAULT", "ENDSELECT", "CALL", "RETURN", "STOP", "ERROR",
            "EXIT", "CYCLE", "GOTO", "GO", "TO", "CONTINUE", "WRITE", "READ", "PRINT",
            "OPEN", "CLOSE", "INQUIRE", "REWIND", "BACKSPACE", "ENDFILE", "FLUSH",
            "ALLOCATE", "DEALLOCATE", "NULLIFY", "WHERE", "ELSEWHERE", "ENDWHERE",
            "FORMAT", "DATA", "COMMON", "ENTRY", "SAVE", "IMPLICIT", "NONE", "USE",
            "ONLY", "CONTAINS", "SUBROUTINE", "FUNCTION", "PROGRAM", "MODULE", "TYPE",
            "CLASS", "INTEGER", "REAL", "DOUBLE", "PRECISION", "LOGICAL", "CHARACTER",
            "COMPLEX", "PARAMETER", "DIMENSION", "EXTERNAL", "INTRINSIC", "POINTER",
            "TARGET", "ALLOCATABLE", "OPTIONAL", "INTENT", "IN", "OUT", "INOUT",
            "PUBLIC", "PRIVATE", "RESULT", "PURE", "ELEMENTAL", "RECURSIVE", "NULL",
            "C_NULL_CHAR", "C_NULL_PTR", "C_NULL_FUNPTR", "ASSIGN", "PAUSE"
        };

        private void DiscoverImplicitReadIdentifiers(string exprText, SymbolContext context)
        {
            if (string.IsNullOrWhiteSpace(exprText)) return;
            string cleaned = Regex.Replace(exprText, @"\b[BbOoZzXx](?:'(?:''|[^'])*'|""(?:""""|[^""])*"")", " ");
            cleaned = Regex.Replace(cleaned, @"'(?:''|[^'])*'|""(?:""""|[^""])*""", " ");
            cleaned = Regex.Replace(cleaned, @"\.[A-Za-z_][A-Za-z0-9_]*\.", " ");

            foreach (Match m in Regex.Matches(cleaned, @"(?<![A-Za-z0-9_$%.])([A-Za-z_][A-Za-z0-9_$]*)(?![A-Za-z0-9_$])"))
            {
                string id = m.Groups[1].Value;
                if (FortranNonVarKeywords.Contains(id)) continue;

                int after = m.Index + m.Length;
                while (after < cleaned.Length && char.IsWhiteSpace(cleaned[after])) after++;
                if (after < cleaned.Length)
                {
                    char nc = cleaned[after];
                    if (nc == '(' || nc == '%') continue;
                    if (nc == '=' && (after + 1 >= cleaned.Length || cleaned[after + 1] != '=')) continue;
                }

                if (context.ResolveVar(id) != null ||
                    context.ResolveSubroutine(id) != null ||
                    context.ResolveType(id) != null ||
                    ResolveGlobalOrImportedSubroutine(id, context) != null)
                    continue;

                EnsureImplicitScalar(id, null, context);
            }
        }

        private void EnsureImplicitScalar(string rawName, string forceType, SymbolContext context)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return;
            if (!string.IsNullOrEmpty(context.FunctionResultFortranName) &&
                string.Equals(rawName, context.FunctionResultFortranName, StringComparison.OrdinalIgnoreCase))
                return;
            if (context.ResolveVar(rawName) != null) return;
            string csType = forceType ?? context.ResolveImplicitCSharpType(rawName, MapRealToFloat);
            string csName = FortranIdentifierHelper.SanitizeIdentifier(rawName);
            if (context.ParentContext != null &&
                (context.ParentContext.ContainsLocalOrParentCSharpName(csName) || string.Equals(FortranIdentifierHelper.UnescapeIdentifier(csName), "args", StringComparison.OrdinalIgnoreCase)))
            {
                string unesc = FortranIdentifierHelper.UnescapeIdentifier(csName);
                string cand = "_loc_" + unesc;
                int suffix = 2;
                while (context.ParentContext.ContainsLocalOrParentCSharpName(cand)) cand = "_loc_" + unesc + "_" + (suffix++);
                csName = cand;
            }
            context.LocalVars[rawName] = new VariableInfo
            {
                RawName = rawName,
                Name = csName,
                CSharpType = csType
            };
        }

        private HashSet<int> FindIfBlocksNeedingFlatten(List<string> lines)
        {
            var flattenIfs = new HashSet<int>();
            var ifStack = new Stack<int>();
            var labelEnclosingIfs = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            var labelRefs = new List<Tuple<string, HashSet<int>>>();

            for (int i = 0; i < lines.Count; i++)
            {
                string work = lines[i].Trim();
                if (string.IsNullOrEmpty(work) || work.StartsWith("//")) continue;

                Match lm = NumericLabelRegex.Match(work);
                if (lm.Success)
                {
                    labelEnclosingIfs[lm.Groups[1].Value] = new HashSet<int>(ifStack);
                    work = lm.Groups[2].Value.Trim();
                }

                if (IfThenRegex.IsMatch(work))
                {
                    ifStack.Push(i);
                    continue;
                }
                Match endM = EndIfDoRegex.Match(work);
                if (endM.Success && string.Equals(endM.Groups[1].Value, "IF", StringComparison.OrdinalIgnoreCase))
                {
                    if (ifStack.Count > 0) ifStack.Pop();
                    continue;
                }

                if (TrySplitSingleLineIf(work, out _, out string innerStmt))
                    work = innerStmt.Trim();

                Match gm = GotoRegex.Match(work);
                if (gm.Success)
                {
                    labelRefs.Add(Tuple.Create(gm.Groups[1].Value, new HashSet<int>(ifStack)));
                    continue;
                }
                Match cgm = ComputedGotoRegex.Match(work);
                if (cgm.Success)
                {
                    foreach (string lbl in cgm.Groups[1].Value.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0))
                        labelRefs.Add(Tuple.Create(lbl, new HashSet<int>(ifStack)));
                    continue;
                }
                foreach (Match ioLbl in Regex.Matches(work, @"\b(?:ERR|END)\s*=\s*(\d+)\b", RegexOptions.IgnoreCase))
                    labelRefs.Add(Tuple.Create(ioLbl.Groups[1].Value, new HashSet<int>(ifStack)));
            }

            foreach (var r in labelRefs)
            {
                if (labelEnclosingIfs.TryGetValue(r.Item1, out HashSet<int> defIfs))
                {
                    foreach (int ifIdx in defIfs)
                        if (!r.Item2.Contains(ifIdx)) flattenIfs.Add(ifIdx);
                }
            }
            return flattenIfs;
        }


        private void EmitExecutableLines(
            StringBuilder sb,
            List<string> lines,
            int indentLevel,
            SymbolContext context,
            string functionResultVar)
        {
            int indent = indentLevel;
            var blockStack = new Stack<BlockFrame>();
            var selectStack = new Stack<SelectCaseFrame>();
            var flattenIfs = FindIfBlocksNeedingFlatten(lines);
            var flatIfBranch = new Dictionary<BlockFrame, int>();
            var associateStack = new Stack<List<Tuple<string, VariableInfo>>>();

            for (int lineIdx = 0; lineIdx < lines.Count; lineIdx++)
            {
                string rawLine = lines[lineIdx];

                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                if (line.StartsWith("//")) { AppendIndented(sb, indent, line); continue; }

                // Skip specification statements (already processed & emitted)
                if (UseRegex.IsMatch(line)) { AppendIndented(sb, indent, "// " + line); continue; }
                // Handle numeric / type / spec skipping safely (never match assignments or END IF / END DO / END SELECT)
                bool isTopLevelAssign = FortranExpressionParser.FindAssignmentEquals(line) > 0;
                if (TryParseDeclaration(line, out _) ||
                    ParameterStmtRegex.IsMatch(line) ||
                    Regex.IsMatch(line, @"^POINTER\s*\(\s*[A-Za-z_$][A-Za-z0-9_$]*\s*,\s*[A-Za-z_$][A-Za-z0-9_$]*\s*\)$", RegexOptions.IgnoreCase) ||
                    (!isTopLevelAssign &&
                     (ImplicitStmtRegex.IsMatch(line) ||
                      StandaloneAttrRegex.IsMatch(line) ||
                      DimensionStmtRegex.IsMatch(line) ||
                      EquivalenceStmtRegex.IsMatch(line) ||
                      CommonStmtRegex.IsMatch(line) ||
                      DataStmtRegex.IsMatch(line))) ||
                    Regex.IsMatch(line, @"^END(?:\s+(?:PROGRAM|SUBROUTINE|FUNCTION|MODULE|INTERFACE)(?:\s+[A-Za-z_][A-Za-z0-9_$]*)?)?$", RegexOptions.IgnoreCase))
                {
                    continue;
                }

                // Handle numeric statement label at start of line
                string pendingLabel = null;
                Match labelMatch = NumericLabelRegex.Match(line);
                if (labelMatch.Success)
                {
                    pendingLabel = labelMatch.Groups[1].Value;
                    string rem = labelMatch.Groups[2].Value.Trim();
                    if (FormatStmtRegex.IsMatch(rem))
                    {
                        AppendIndented(sb, indent, "// FORMAT " + pendingLabel + ": " + rem);
                        continue;
                    }
                    line = rem;
                }

                // Check if pendingLabel closes one or more labeled DO loops
                bool closesLabeledDo = pendingLabel != null && blockStack.Any(b => b.Kind == "DO_LABEL" && b.TargetLabel == pendingLabel);

                if (closesLabeledDo && Regex.IsMatch(line, @"^CONTINUE$", RegexOptions.IgnoreCase))
                {
                    AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                    CloseLabeledDoFrames(sb, blockStack, pendingLabel, indentLevel, ref indent);
                    continue;
                }

                // Handle block closing / branch statements that must NOT have a bare label immediately before '}'
                if (EndSelectRegex.IsMatch(line) && selectStack.Count > 0)
                {
                    SelectCaseFrame frame = selectStack.Pop();
                    if (frame.HasOpenScope) { indent--; AppendIndented(sb, indent, "}"); }
                    if (frame.HasOpenCase) AppendIndented(sb, indent, "break;");
                    indent = frame.BaseIndent;
                    AppendIndented(sb, indent, "}");
                    if (blockStack.Count > 0 && blockStack.Peek().Kind == "SELECT") blockStack.Pop();
                    if (pendingLabel != null) AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                    continue;
                }

                Match endIfDo = EndIfDoRegex.Match(line);
                if (endIfDo.Success)
                {
                    if (pendingLabel != null) AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                    if (blockStack.Count > 0)
                    {
                        BlockFrame bf = blockStack.Pop();
                        if (bf.Kind == "FLAT_IF")
                        {
                            if (bf.TargetLabel != "HAS_ELSE") AppendIndented(sb, indent, bf.ExitLabel + "_" + flatIfBranch[bf] + ": ;");
                            AppendIndented(sb, indent, bf.ExitLabel + "_end: ;");
                            continue;
                        }

                        if (!string.IsNullOrEmpty(bf.CycleLabel)) AppendIndented(sb, indent, bf.CycleLabel + ": ;");
                        indent = Math.Max(indentLevel, bf.BaseIndent);
                        AppendIndented(sb, indent, "}");
                        if (!string.IsNullOrEmpty(bf.ExitLabel)) AppendIndented(sb, indent, bf.ExitLabel + ": ;");
                    }
                    else
                    {
                        indent = Math.Max(indentLevel, indent - 1);
                        AppendIndented(sb, indent, "}");
                    }
                    continue;
                }

                if (Regex.IsMatch(line, @"^END\s*WHERE(?:\s+[A-Za-z_]\w*)?$", RegexOptions.IgnoreCase))
                {
                    if (pendingLabel != null) AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                    if (blockStack.Count > 0 && blockStack.Peek().Kind == "WHERE")
                    {
                        BlockFrame wf = blockStack.Pop();
                        indent = Math.Max(indentLevel, wf.BaseIndent + 1);
                        AppendIndented(sb, indent, "}");
                        indent = Math.Max(indentLevel, wf.BaseIndent);
                        // Close loop braces for WHERE
                        int loopCount = wf.WhereBounds != null ? wf.WhereBounds.Count : 1;
                        for (int lc = 0; lc < loopCount; lc++) AppendIndented(sb, indent, "}");
                    }
                    continue;
                }

                if (EndAssociateRegex.IsMatch(line))
                {
                    if (pendingLabel != null) AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                    if (associateStack.Count > 0)
                    {
                        foreach (var saved in associateStack.Pop())
                        {
                            if (saved.Item2 != null) context.LocalVars[saved.Item1] = saved.Item2;
                            else context.LocalVars.Remove(saved.Item1);
                        }
                    }
                    if (blockStack.Count > 0 && blockStack.Peek().Kind == "ASSOCIATE")
                    {
                        indent = Math.Max(indentLevel, blockStack.Pop().BaseIndent);
                        AppendIndented(sb, indent, "}");
                    }
                    continue;
                }


                if (Regex.IsMatch(line, @"^ELSE\s*WHERE\b", RegexOptions.IgnoreCase))
                {
                    if (blockStack.Count > 0 && blockStack.Peek().Kind == "WHERE")
                    {
                        BlockFrame wf = blockStack.Peek();
                        indent = Math.Max(indentLevel, wf.BaseIndent + 1);
                        AppendIndented(sb, indent, "}");
                        AppendIndented(sb, indent, "else");
                        AppendIndented(sb, indent, "{");
                        indent++;
                    }
                    continue;
                }

                if (ElseRegex.IsMatch(line))
                {
                    if (blockStack.Count > 0 && blockStack.Peek().Kind == "FLAT_IF")
                    {
                        BlockFrame fbf = blockStack.Peek();
                        fbf.TargetLabel = "HAS_ELSE";
                        AppendIndented(sb, indent, "goto " + fbf.ExitLabel + "_end;");
                        AppendIndented(sb, indent, fbf.ExitLabel + "_" + flatIfBranch[fbf] + ": ;");
                        if (pendingLabel != null) AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                        continue;
                    }

                    if (blockStack.Count > 0 && blockStack.Peek().Kind == "IF")
                        indent = Math.Max(indentLevel, blockStack.Peek().BaseIndent);
                    else
                        indent = Math.Max(indentLevel, indent - 1);
                    AppendIndented(sb, indent, "}");
                    if (pendingLabel != null) AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                    AppendIndented(sb, indent, "else");
                    AppendIndented(sb, indent, "{");
                    indent++;
                    continue;
                }

                Match elseIfMatch = ElseIfRegex.Match(line);
                if (elseIfMatch.Success)
                {
                    if (blockStack.Count > 0 && blockStack.Peek().Kind == "FLAT_IF")
                    {
                        BlockFrame fbf = blockStack.Peek();
                        int curB = flatIfBranch[fbf];
                        flatIfBranch[fbf] = curB + 1;
                        AppendIndented(sb, indent, "goto " + fbf.ExitLabel + "_end;");
                        AppendIndented(sb, indent, fbf.ExitLabel + "_" + curB + ": ;");
                        if (pendingLabel != null) AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                        ExprResult flatCondRes = ParseExpr(elseIfMatch.Groups[1].Value, context, "bool", null, true);
                        AppendIndented(sb, indent, "if (!(" + GetExprParser().EnsureBooleanCSharp(flatCondRes.Code, flatCondRes) + ")) goto " + fbf.ExitLabel + "_" + (curB + 1) + ";");
                        continue;
                    }

                    if (blockStack.Count > 0 && blockStack.Peek().Kind == "IF")
                        indent = Math.Max(indentLevel, blockStack.Peek().BaseIndent);
                    else
                        indent = Math.Max(indentLevel, indent - 1);
                    AppendIndented(sb, indent, "}");
                    if (pendingLabel != null) AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                    ExprResult condRes = ParseExpr(elseIfMatch.Groups[1].Value, context, "bool", null, true);
                    AppendIndented(sb, indent, "else if (" + GetExprParser().EnsureBooleanCSharp(condRes.Code, condRes) + ")");
                    AppendIndented(sb, indent, "{");
                    indent++;
                    continue;
                }

                // Emit label before normal statements
                if (pendingLabel != null)
                {
                    if (Regex.IsMatch(line, @"^CONTINUE$", RegexOptions.IgnoreCase))
                    {
                        AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                        continue;
                    }
                    AppendIndented(sb, indent, "L" + pendingLabel + ": ;");
                }

                if (Regex.IsMatch(line, @"^CONTINUE$", RegexOptions.IgnoreCase)) continue;

                // ENTRY statement inside subroutine
                Match entryMatch = EntryStmtRegex.Match(line);
                if (entryMatch.Success)
                {
                    AppendIndented(sb, indent, "_lbl_entry_" + FortranIdentifierHelper.UnescapeIdentifier(FortranIdentifierHelper.SanitizeIdentifier(entryMatch.Groups[1].Value.Trim())) + ": ;");
                    continue;
                }

                // SELECT CASE
                Match selectMatch = SelectCaseRegex.Match(line);
                if (selectMatch.Success)
                {
                    var pre = new List<string>();
                    ExprResult selRes = ParseExpr(selectMatch.Groups[2].Value, context, null, pre, true);
                    foreach (string p in pre) AppendIndented(sb, indent, p);
                    string selCode = selRes.ElementType == "string" ? ("(" + selRes.Code + " ?? string.Empty).TrimEnd()") : selRes.Code;
                    AppendIndented(sb, indent, "switch (" + selCode + ")");
                    AppendIndented(sb, indent, "{");
                    selectStack.Push(new SelectCaseFrame
                    {
                        HasOpenCase = false,
                        HasOpenScope = false,
                        BaseIndent = indent,
                        SelectorType = selRes.ElementType,
                        ConstructName = selectMatch.Groups[1].Success ? selectMatch.Groups[1].Value : null
                    });
                    blockStack.Push(new BlockFrame { Kind = "SELECT", BaseIndent = indent });
                    indent++;
                    continue;
                }

                Match caseMatch = CaseRegex.Match(line);
                if (caseMatch.Success && selectStack.Count > 0)
                {
                    SelectCaseFrame frame = selectStack.Peek();
                    if (frame.HasOpenScope) { AppendIndented(sb, frame.BaseIndent + 2, "}"); frame.HasOpenScope = false; }
                    if (frame.HasOpenCase) { AppendIndented(sb, frame.BaseIndent + 2, "break;"); }
                    indent = frame.BaseIndent + 1;
                    foreach (string lbl in BuildSwitchCaseLabels(caseMatch.Groups[1].Value, frame.IsStringSelector, context))
                        AppendIndented(sb, indent, lbl);
                    AppendIndented(sb, frame.BaseIndent + 2, "{");
                    indent = frame.BaseIndent + 3;
                    frame.HasOpenCase = true;
                    frame.HasOpenScope = true;
                    continue;
                }

                if (CaseDefaultRegex.IsMatch(line) && selectStack.Count > 0)
                {
                    SelectCaseFrame frame = selectStack.Peek();
                    if (frame.HasOpenScope) { AppendIndented(sb, frame.BaseIndent + 2, "}"); frame.HasOpenScope = false; }
                    if (frame.HasOpenCase) { AppendIndented(sb, frame.BaseIndent + 2, "break;"); }
                    indent = frame.BaseIndent + 1;
                    AppendIndented(sb, indent, "default:");
                    AppendIndented(sb, frame.BaseIndent + 2, "{");
                    indent = frame.BaseIndent + 3;
                    frame.HasOpenCase = true;
                    frame.HasOpenScope = true;
                    continue;
                }

                Match assocMatch = AssociateRegex.Match(line);
                if (assocMatch.Success)
                {
                    AppendIndented(sb, indent, "{");
                    blockStack.Push(new BlockFrame
                    {
                        Kind = "ASSOCIATE",
                        ConstructName = assocMatch.Groups[1].Success ? assocMatch.Groups[1].Value : null,
                        BaseIndent = indent
                    });
                    indent++;
                    var savedBindings = new List<Tuple<string, VariableInfo>>();
                    foreach (string rawBind in FortranExpressionParser.SplitTopLevel(assocMatch.Groups[2].Value, ','))
                    {
                        int aIdx = FindTopLevelPointerArrow(rawBind);
                        if (aIdx <= 0) continue;
                        string aliasRaw = rawBind.Substring(0, aIdx).Trim();
                        string targetRaw = rawBind.Substring(aIdx + 2).Trim();
                        if (string.IsNullOrEmpty(aliasRaw) || string.IsNullOrEmpty(targetRaw)) continue;

                        var pre = new List<string>();
                        ExprResult targetRes = ParseExpr(targetRaw, context, null, pre, true);
                        foreach (string p in pre) AppendIndented(sb, indent, p);

                        string aliasCs = FortranIdentifierHelper.SanitizeIdentifier(aliasRaw);
                        if (context.ParentContext != null && context.ParentContext.ContainsLocalOrParentCSharpName(aliasCs))
                            aliasCs = "_assoc_" + FortranIdentifierHelper.UnescapeIdentifier(aliasCs);

                        AppendIndented(sb, indent, "var " + aliasCs + " = " + targetRes.Code + ";");

                        context.LocalVars.TryGetValue(aliasRaw, out VariableInfo prevVar);
                        savedBindings.Add(Tuple.Create(aliasRaw, prevVar));
                        context.LocalVars[aliasRaw] = new VariableInfo
                        {
                            RawName = aliasRaw,
                            Name = aliasCs,
                            CSharpType = string.IsNullOrEmpty(targetRes.ElementType) ? "double" : targetRes.ElementType,
                            IsArray = targetRes.IsArray,
                            IsDerivedType = targetRes.IsDerivedType,
                            CharLength = targetRes.ResolvedVar != null ? targetRes.ResolvedVar.CharLength : 0,
                            CharLengthExpr = targetRes.ResolvedVar != null ? targetRes.ResolvedVar.CharLengthExpr : null,
                            IsAssumedCharLength = targetRes.ResolvedVar != null && targetRes.ResolvedVar.IsAssumedCharLength,
                            Dimensions = targetRes.ResolvedVar != null ? targetRes.ResolvedVar.Dimensions : null
                        };
                    }
                    associateStack.Push(savedBindings);
                    continue;
                }

                // IF (...) THEN
                Match ifThenMatch = IfThenRegex.Match(line);
                if (ifThenMatch.Success)
                {
                    var pre = new List<string>();
                    ExprResult condRes = ParseExpr(ifThenMatch.Groups[2].Value, context, "bool", pre, true);
                    foreach (string p in pre) AppendIndented(sb, indent, p);
                    string condCs = GetExprParser().EnsureBooleanCSharp(condRes.Code, condRes);
                    if (flattenIfs.Contains(lineIdx))
                    {
                        string flatPrefix = "_fIf" + (_tempVarCounter++);
                        AppendIndented(sb, indent, "if (!(" + condCs + ")) goto " + flatPrefix + "_0;");
                        var fbf = new BlockFrame { Kind = "FLAT_IF", ConstructName = ifThenMatch.Groups[1].Success ? ifThenMatch.Groups[1].Value : null, ExitLabel = flatPrefix, BaseIndent = indent };
                        flatIfBranch[fbf] = 0;
                        blockStack.Push(fbf);
                    }
                    else
                    {
                        AppendIndented(sb, indent, "if (" + condCs + ")");
                        AppendIndented(sb, indent, "{");
                        blockStack.Push(new BlockFrame { Kind = "IF", ConstructName = ifThenMatch.Groups[1].Success ? ifThenMatch.Groups[1].Value : null, BaseIndent = indent });
                        indent++;
                    }
                    continue;
                }

                // Block WHERE (mask) vs Single-line WHERE (mask) assign
                if (Regex.IsMatch(line, @"^WHERE\s*\(", RegexOptions.IgnoreCase))
                {
                    if (TryEmitWhereStatement(sb, line, blockStack, ref indent, context))
                        continue;
                }

                // DO WHILE
                Match doWhileMatch = DoWhileRegex.Match(line);
                if (doWhileMatch.Success)
                {
                    string cName = doWhileMatch.Groups[1].Success ? doWhileMatch.Groups[1].Value : null;
                    string cNorm = !string.IsNullOrEmpty(cName) ? cName.ToLowerInvariant() : null;
                    ExprResult condRes = ParseExpr(doWhileMatch.Groups[2].Value, context, "bool", null, true);
                    AppendIndented(sb, indent, "while (" + GetExprParser().EnsureBooleanCSharp(condRes.Code, condRes) + ")");
                    AppendIndented(sb, indent, "{");
                    blockStack.Push(new BlockFrame
                    {
                        Kind = "DO",
                        ConstructName = cName,
                        CycleLabel = !string.IsNullOrEmpty(cNorm) ? ("_cyc_" + cNorm) : null,
                        ExitLabel = !string.IsNullOrEmpty(cNorm) ? ("_ext_" + cNorm) : null,
                        BaseIndent = indent
                    });
                    indent++;
                    continue;
                }

                // Labeled DO loop: DO 100 I = 1, N [, step]
                Match doLabelMatch = DoLabelLoopRegex.Match(line);
                if (doLabelMatch.Success)
                {
                    string cName = doLabelMatch.Groups[1].Success ? doLabelMatch.Groups[1].Value : null;
                    string targetLabel = doLabelMatch.Groups[2].Value;
                    string loopVarRaw = doLabelMatch.Groups[3].Value;
                    string boundsText = doLabelMatch.Groups[4].Value;
                    if (EmitDoForHeader(sb, loopVarRaw, boundsText, cName, targetLabel, blockStack, ref indent, context))
                        continue;
                }

                // Standard DO loop: DO I = 1, N [, step]
                Match doLoopMatch = DoLoopRegex.Match(line);
                if (doLoopMatch.Success)
                {
                    string cName = doLoopMatch.Groups[1].Success ? doLoopMatch.Groups[1].Value : null;
                    string loopVarRaw = doLoopMatch.Groups[2].Value;
                    string boundsText = doLoopMatch.Groups[3].Value;
                    if (EmitDoForHeader(sb, loopVarRaw, boundsText, cName, null, blockStack, ref indent, context))
                        continue;
                }

                // Infinite DO
                Match doForeverMatch = DoForeverRegex.Match(line);
                if (doForeverMatch.Success)
                {
                    string cName = doForeverMatch.Groups[1].Success ? doForeverMatch.Groups[1].Value : null;
                    string cNorm = !string.IsNullOrEmpty(cName) ? cName.ToLowerInvariant() : null;
                    AppendIndented(sb, indent, "while (true)");
                    AppendIndented(sb, indent, "{");
                    blockStack.Push(new BlockFrame
                    {
                        Kind = "DO",
                        ConstructName = cName,
                        CycleLabel = !string.IsNullOrEmpty(cNorm) ? ("_cyc_" + cNorm) : null,
                        ExitLabel = !string.IsNullOrEmpty(cNorm) ? ("_ext_" + cNorm) : null,
                        BaseIndent = indent
                    });
                    indent++;
                    continue;
                }

                // Arithmetic IF: IF (expr) L1, L2, L3
                if (TryEmitArithmeticIf(sb, line, indent, context))
                {
                    if (closesLabeledDo) CloseLabeledDoFrames(sb, blockStack, pendingLabel, indentLevel, ref indent);
                    continue;
                }

                // Single-line IF (cond) stmt
                if (TrySplitSingleLineIf(line, out string singleIfCond, out string singleIfBody))
                {
                    var pre = new List<string>();
                    ExprResult condRes = ParseExpr(singleIfCond, context, "bool", pre, true);
                    foreach (string p in pre) AppendIndented(sb, indent, p);
                    string cond = GetExprParser().EnsureBooleanCSharp(condRes.Code, condRes);
                    List<string> innerStmts = ConvertStatementLines(singleIfBody, context, functionResultVar, blockStack);
                    if (innerStmts.Count == 1 && !innerStmts[0].TrimStart().StartsWith("//"))
                    {
                        AppendIndented(sb, indent, "if (" + cond + ") " + innerStmts[0]);
                    }
                    else
                    {
                        AppendIndented(sb, indent, "if (" + cond + ")");
                        AppendIndented(sb, indent, "{");
                        foreach (string s in innerStmts) AppendIndented(sb, indent + 1, s);
                        AppendIndented(sb, indent, "}");
                    }
                    if (closesLabeledDo) CloseLabeledDoFrames(sb, blockStack, pendingLabel, indentLevel, ref indent);
                    continue;
                }

                // Normal statement(s)
                foreach (string stmtLine in ConvertStatementLines(line, context, functionResultVar, blockStack))
                {
                    AppendIndented(sb, indent, stmtLine);
                }

                if (closesLabeledDo)
                {
                    CloseLabeledDoFrames(sb, blockStack, pendingLabel, indentLevel, ref indent);
                }
            }

            // Safety close any unclosed blocks
            while (selectStack.Count > 0)
            {
                var sf = selectStack.Pop();
                if (sf.HasOpenScope) AppendIndented(sb, sf.BaseIndent + 2, "}");
                if (sf.HasOpenCase) AppendIndented(sb, sf.BaseIndent + 2, "break;");
                AppendIndented(sb, sf.BaseIndent, "}");
            }
            while (blockStack.Count > 0)
            {
                var bf = blockStack.Pop();
                if (bf.Kind == "SELECT" || bf.Kind == "FLAT_IF") continue;
                indent = Math.Max(indentLevel, bf.BaseIndent);
                AppendIndented(sb, indent, "}");
            }
        }

        private void CloseLabeledDoFrames(StringBuilder sb, Stack<BlockFrame> blockStack, string label, int minIndent, ref int indent)
        {
            while (blockStack.Count > 0 && blockStack.Peek().Kind == "DO_LABEL" && blockStack.Peek().TargetLabel == label)
            {
                BlockFrame bf = blockStack.Pop();
                if (!string.IsNullOrEmpty(bf.CycleLabel)) AppendIndented(sb, indent, bf.CycleLabel + ": ;");
                indent = Math.Max(minIndent, bf.BaseIndent);
                AppendIndented(sb, indent, "}");
                if (!string.IsNullOrEmpty(bf.ExitLabel)) AppendIndented(sb, indent, bf.ExitLabel + ": ;");
            }
        }

        private bool EmitDoForHeader(
            StringBuilder sb,
            string loopVarRaw,
            string boundsText,
            string constructName,
            string targetLabel,
            Stack<BlockFrame> blockStack,
            ref int indent,
            SymbolContext context)
        {
            List<string> bounds = FortranExpressionParser.SplitTopLevel(boundsText, ',');
            if (bounds.Count < 2) return false;

            string loopVar = Expr(loopVarRaw, context);
            var pre = new List<string>();
            string start = ExprIntDim(bounds[0].Trim(), context, pre);
            string end = ExprIntDim(bounds[1].Trim(), context, pre);
            string step = bounds.Count >= 3 ? ExprIntDim(bounds[2].Trim(), context, pre) : "1";
            foreach (string p in pre) AppendIndented(sb, indent, p);

            int stepInt;
            if (int.TryParse(step, out stepInt))
            {
                string cmp = stepInt < 0 ? ">=" : "<=";
                string upd = stepInt == 1 ? (loopVar + "++") : (stepInt == -1 ? (loopVar + "--") : (loopVar + " += " + stepInt));
                AppendIndented(sb, indent, "for (" + loopVar + " = " + start + "; " + loopVar + " " + cmp + " " + end + "; " + upd + ")");
            }
            else if (step.StartsWith("-"))
            {
                AppendIndented(sb, indent, "for (" + loopVar + " = " + start + "; " + loopVar + " >= " + end + "; " + loopVar + " += " + step + ")");
            }
            else
            {
                string stepTmp = "_step" + (_tempVarCounter++);
                string endTmp = "_end" + (_tempVarCounter++);
                AppendIndented(sb, indent, "int " + stepTmp + " = " + step + "; int " + endTmp + " = " + end + ";");
                AppendIndented(sb, indent, "for (" + loopVar + " = " + start + "; " + stepTmp + " >= 0 ? " + loopVar + " <= " + endTmp + " : " + loopVar + " >= " + endTmp + "; " + loopVar + " += " + stepTmp + ")");
            }

            string cNorm = !string.IsNullOrEmpty(constructName) ? constructName.ToLowerInvariant() : null;
            AppendIndented(sb, indent, "{");
            blockStack.Push(new BlockFrame
            {
                Kind = string.IsNullOrEmpty(targetLabel) ? "DO" : "DO_LABEL",
                TargetLabel = targetLabel,
                ConstructName = constructName,
                CycleLabel = !string.IsNullOrEmpty(cNorm) ? ("_cyc_" + cNorm) : null,
                ExitLabel = !string.IsNullOrEmpty(cNorm) ? ("_ext_" + cNorm) : null,
                BaseIndent = indent
            });
            indent++;
            return true;
        }

        private bool TryEmitWhereStatement(StringBuilder sb, string line, Stack<BlockFrame> blockStack, ref int indent, SymbolContext context)
        {
            int openIdx = line.IndexOf('(');
            int closeIdx = FortranExpressionParser.FindMatchingParen(line, openIdx);
            if (closeIdx <= openIdx) return false;

            string maskText = line.Substring(openIdx + 1, closeIdx - openIdx - 1).Trim();
            string remainder = line.Substring(closeIdx + 1).Trim();

            var pre = new List<string>();
            ExprResult maskRes = ParseExpr(maskText, context, "bool", pre, false);
            foreach (string p in pre) AppendIndented(sb, indent, p);

            string maskVar = "_whMask" + (_tempVarCounter++);
            string maskType = maskRes.Rank <= 1 ? "bool[]" : ("bool[" + new string(',', maskRes.Rank - 1) + "]");
            AppendIndented(sb, indent, maskType + " " + maskVar + " = " + maskRes.Code + ";");

            if (string.IsNullOrEmpty(remainder))
            {
                // Block WHERE
                int baseIndent = indent;
                var dims = new List<string>();
                for (int r = 0; r < Math.Max(1, maskRes.Rank); r++)
                {
                    string idxVar = "_wi" + (_tempVarCounter++);
                    dims.Add(idxVar);
                    string lenCall = maskRes.Rank <= 1 ? (maskVar + ".Length") : (maskVar + ".GetLength(" + r + ")");
                    AppendIndented(sb, indent, "for (int " + idxVar + " = 0; " + idxVar + " < " + lenCall + "; " + idxVar + "++)");
                    AppendIndented(sb, indent, "{");
                }
                string idxList = string.Join(", ", dims);
                AppendIndented(sb, indent, "if (" + maskVar + "[" + idxList + "])");
                AppendIndented(sb, indent, "{");
                blockStack.Push(new BlockFrame { Kind = "WHERE", WhereMaskVar = maskVar, WhereBounds = dims, BaseIndent = baseIndent });
                indent += 2;
                return true;
            }
            else
            {
                // Single-line WHERE (mask) lhs = rhs
                int eq = FortranExpressionParser.FindAssignmentEquals(remainder);
                if (eq > 0)
                {
                    string rawLhs = remainder.Substring(0, eq).Trim();
                    string rawRhs = remainder.Substring(eq + 1).Trim();
                    string lhsCode = Expr(rawLhs, context, null);
                    string rhsCode = Expr(rawRhs, context, null);
                    if (maskRes.Rank <= 1)
                    {
                        string iv = "_wi" + (_tempVarCounter++);
                        AppendIndented(sb, indent, "for (int " + iv + " = 0; " + iv + " < " + maskVar + ".Length; " + iv + "++) if (" + maskVar + "[" + iv + "]) " + lhsCode + "[" + iv + "] = " + rhsCode + ";");
                    }
                    else
                    {
                        AppendIndented(sb, indent, "// WHERE: " + line);
                    }
                    return true;
                }
            }
            return false;
        }

        private bool TryEmitArithmeticIf(StringBuilder sb, string line, int indent, SymbolContext context)
        {
            if (!Regex.IsMatch(line, @"^IF\s*\(", RegexOptions.IgnoreCase)) return false;
            int openIdx = line.IndexOf('(');
            int closeIdx = FortranExpressionParser.FindMatchingParen(line, openIdx);
            if (closeIdx <= openIdx) return false;
            string rem = line.Substring(closeIdx + 1).Trim();
            Match lm = Regex.Match(rem, @"^(\d+)\s*,\s*(\d+)\s*,\s*(\d+)$");
            if (!lm.Success) return false;

            string condExpr = Expr(line.Substring(openIdx + 1, closeIdx - openIdx - 1).Trim(), context, null);
            string tmp = "_aif" + (_tempVarCounter++);
            AppendIndented(sb, indent, "var " + tmp + " = " + condExpr + ";");
            AppendIndented(sb, indent, "if (" + tmp + " < 0) goto L" + lm.Groups[1].Value + "; else if (" + tmp + " == 0) goto L" + lm.Groups[2].Value + "; else goto L" + lm.Groups[3].Value + ";");
            return true;
        }

        private bool TrySplitSingleLineIf(string line, out string condition, out string innerStatement)
        {
            condition = null;
            innerStatement = null;
            if (!Regex.IsMatch(line, @"^IF\s*\(", RegexOptions.IgnoreCase)) return false;
            int openIdx = line.IndexOf('(');
            int closeIdx = FortranExpressionParser.FindMatchingParen(line, openIdx);
            if (closeIdx <= openIdx || closeIdx >= line.Length - 1) return false;

            string remainder = line.Substring(closeIdx + 1).Trim();
            if (string.IsNullOrEmpty(remainder) ||
                Regex.IsMatch(remainder, @"^THEN(?:\s+\w+)?$", RegexOptions.IgnoreCase) ||
                Regex.IsMatch(remainder, @"^\d+\s*,\s*\d+\s*,\s*\d+$"))
                return false;

            condition = line.Substring(openIdx + 1, closeIdx - openIdx - 1).Trim();
            innerStatement = remainder;
            return true;
        }

        private List<string> BuildSwitchCaseLabels(string selectorList, bool isStringSelector, SymbolContext context)
        {
            var labels = new List<string>();
            foreach (string rawItem in FortranExpressionParser.SplitTopLevel(selectorList, ','))
            {
                string item = rawItem.Trim();
                if (string.IsNullOrEmpty(item)) continue;

                List<string> rangeParts = FortranExpressionParser.SplitTopLevel(item, ':');
                if (rangeParts.Count >= 2)
                {
                    string lowRaw = rangeParts[0].Trim(), highRaw = rangeParts[1].Trim();
                    string pv = "_c" + (_caseVarCounter++);
                    if (isStringSelector)
                    {
                        string lowExpr = string.IsNullOrEmpty(lowRaw) ? null : ("(" + Expr(lowRaw, context, "string") + ").TrimEnd()");
                        string highExpr = string.IsNullOrEmpty(highRaw) ? null : ("(" + Expr(highRaw, context, "string") + ").TrimEnd()");
                        if (lowExpr != null && highExpr != null)
                            labels.Add("case var " + pv + " when (string.CompareOrdinal(" + pv + ", " + lowExpr + ") >= 0 && string.CompareOrdinal(" + pv + ", " + highExpr + ") <= 0):");
                        else if (lowExpr != null)
                            labels.Add("case var " + pv + " when (string.CompareOrdinal(" + pv + ", " + lowExpr + ") >= 0):");
                        else if (highExpr != null)
                            labels.Add("case var " + pv + " when (string.CompareOrdinal(" + pv + ", " + highExpr + ") <= 0):");
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(lowRaw) && !string.IsNullOrEmpty(highRaw))
                            labels.Add("case var " + pv + " when (" + pv + " >= " + Expr(lowRaw, context) + " && " + pv + " <= " + Expr(highRaw, context) + "):");
                        else if (!string.IsNullOrEmpty(lowRaw))
                            labels.Add("case var " + pv + " when (" + pv + " >= " + Expr(lowRaw, context) + "):");
                        else if (!string.IsNullOrEmpty(highRaw))
                            labels.Add("case var " + pv + " when (" + pv + " <= " + Expr(highRaw, context) + "):");
                    }
                }
                else
                {
                    ExprResult caseRes = ParseExpr(item, context, isStringSelector ? "string" : null);
                    if (isStringSelector && caseRes.IsStringLiteral && caseRes.RawStringValue != null)
                    {
                        string trimmedLit = "\"" + caseRes.RawStringValue.TrimEnd().Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\0", "\\0") + "\"";
                        labels.Add("case " + trimmedLit + ":");
                    }
                    else if (IsConstantCSharpExpression(caseRes.Code, context))
                    {
                        labels.Add("case " + caseRes.Code + ":");
                    }
                    else
                    {
                        string pv = "_c" + (_caseVarCounter++);
                        if (isStringSelector)
                        {
                            _usesRuntimeHelpers = true;
                            labels.Add("case var " + pv + " when FortranStringEquals(" + pv + ", " + caseRes.Code + "):");
                        }
                        else
                        {
                            labels.Add("case var " + pv + " when (" + pv + " == " + caseRes.Code + "):");
                        }
                    }
                }
            }
            return labels;
        }

        private void EmitVariableDeclaration(StringBuilder sb, int indent, VariableInfo v, SymbolContext context, bool isStatic)
        {
            CanonicalizeVariableWithContext(v, context);
            v.IsEmitConst = false;
            string access = isStatic ? "public static " : string.Empty;
            string typeName = QualifyTypeForEmit(context, v.CSharpType, v.IsArray, v.Rank);

            if (v.IsProcedurePointer)
            {
                AppendIndented(sb, indent, access + typeName + " " + v.Name + " = null;");
                return;
            }

            if (v.IsDualRank)
            {
                _usesRuntimeHelpers = true;
                string elemQual = QualifyTypeForEmit(context, v.CSharpType);
                var dims1 = v.Rank == 1 ? v.Dimensions : v.AltDimensions;
                var dims2 = v.Rank == 2 ? v.Dimensions : v.AltDimensions;
                Func<ArrayDimension, string> dimLen = d =>
                {
                    string up = ExprIntDim(d.UpperBound, context), lo = ExprIntDim(d.LowerBound, context);
                    if (lo == "1") return up;
                    if (int.TryParse(lo, out int li) && int.TryParse(up, out int ui)) return Math.Max(0, ui - li + 1).ToString();
                    return "(" + up + ") - (" + lo + ") + 1";
                };
                string d1 = dims1 != null && dims1.Count >= 1 ? dimLen(dims1[0]) : "0";
                string d20 = dims2 != null && dims2.Count >= 1 ? dimLen(dims2[0]) : "0";
                string d21 = dims2 != null && dims2.Count >= 2 ? dimLen(dims2[1]) : "0";
                AppendIndented(sb, indent, access + "DualRankArray<" + elemQual + "> " + v.Name + " = new DualRankArray<" + elemQual + ">(" + d1 + ", " + d20 + ", " + d21 + ");");
                return;
            }

            if (v.IsArray)
            {
                if (v.IsAllocatable || v.IsPointer || HasAssumedShapeDimension(v))
                {
                    AppendIndented(sb, indent, access + typeName + " " + v.Name + " = null;");
                }
                else if (!string.IsNullOrEmpty(v.InitialValue))
                {
                    var slashItems = FortranExpressionParser.SplitTopLevel(v.InitialValue, ',');
                    if (slashItems.Count > 1 && v.InitialValue.IndexOf("(/", StringComparison.Ordinal) < 0 && !v.InitialValue.TrimStart().StartsWith("["))
                    {
                        var expanded = ExpandDataRepeatValues(v.InitialValue);
                        string elemQual = QualifyTypeForEmit(context, v.CSharpType);
                        var elems = expanded.Select(ev => GetExprParser().CoerceScalarForAssignment(ParseExpr(ev, context, v.CSharpType), v.CSharpType)).ToList();
                        if (v.Rank == 1)
                            AppendIndented(sb, indent, access + typeName + " " + v.Name + " = new " + elemQual + "[] { " + string.Join(", ", elems) + " };");
                        else if (v.Rank == 2 && v.Dimensions.Count == 2)
                        {
                            _usesRuntimeHelpers = true;
                            AppendIndented(sb, indent, access + typeName + " " + v.Name + " = Reshape2D(new " + elemQual + "[] { " + string.Join(", ", elems) + " }, " + ExprIntDim(v.Dimensions[0].UpperBound, context) + ", " + ExprIntDim(v.Dimensions[1].UpperBound, context) + ");");
                        }
                        else
                        {
                            AppendIndented(sb, indent, access + typeName + " " + v.Name + " = " + BuildArrayAllocationExpression(v, context) + ";");
                        }
                    }
                    else
                    {
                        ExprResult initRes = ParseExpr(v.InitialValue, context, v.CSharpType);
                        if (initRes.Rank == 0)
                        {
                            string alloc = BuildArrayAllocationExpression(v, context);
                            string cVal = GetExprParser().CoerceScalarForAssignment(initRes, v.CSharpType);
                            bool isZeroDef = cVal == "0" || cVal == "0.0" || cVal == "0.0f" || cVal == "false" || cVal == "\"\"" || cVal == "null";
                            if (!isZeroDef && v.Rank >= 1 && v.Rank <= 3)
                            {
                                _usesRuntimeHelpers = true;
                                AppendIndented(sb, indent, access + typeName + " " + v.Name + " = InitFilledArray(" + alloc + ", " + cVal + ");");
                            }
                            else
                            {
                                AppendIndented(sb, indent, access + typeName + " " + v.Name + " = " + alloc + ";");
                            }
                        }
                        else if (v.Rank == 2 && initRes.Rank == 1 && v.Dimensions.Count == 2)
                        {
                            _usesRuntimeHelpers = true;
                            string d0 = ExprIntDim(v.Dimensions[0].UpperBound, context);
                            string d1 = ExprIntDim(v.Dimensions[1].UpperBound, context);
                            AppendIndented(sb, indent, access + typeName + " " + v.Name + " = Reshape2D(" + initRes.Code + ", " + d0 + ", " + d1 + ");");
                        }
                        else if (v.Rank == 3 && initRes.Rank == 1 && v.Dimensions.Count == 3)
                        {
                            _usesRuntimeHelpers = true;
                            string d0 = ExprIntDim(v.Dimensions[0].UpperBound, context);
                            string d1 = ExprIntDim(v.Dimensions[1].UpperBound, context);
                            string d2 = ExprIntDim(v.Dimensions[2].UpperBound, context);
                            AppendIndented(sb, indent, access + typeName + " " + v.Name + " = Reshape3D(" + initRes.Code + ", " + d0 + ", " + d1 + ", " + d2 + ");");
                        }
                        else
                        {
                            AppendIndented(sb, indent, access + typeName + " " + v.Name + " = " + initRes.Code + ";");
                        }
                    }
                }
                else
                {
                    AppendIndented(sb, indent, access + typeName + " " + v.Name + " = " + BuildArrayAllocationExpression(v, context) + ";");
                }
                return;
            }

            if (v.CSharpType == "string" && (v.CharLength > 0 || (!v.IsAssumedCharLength && !string.IsNullOrEmpty(v.CharLengthExpr))))
            {
                string lenExpr = v.CharLength > 0
                    ? v.CharLength.ToString()
                    : ExprIntDim(v.CharLengthExpr, context);
                if (string.IsNullOrWhiteSpace(lenExpr)) lenExpr = "0";
                if (Regex.IsMatch(lenExpr, @"\b" + Regex.Escape(FortranIdentifierHelper.UnescapeIdentifier(v.Name)) + @"\b"))
                    lenExpr = "0";
                if (!string.IsNullOrEmpty(v.InitialValue))
                {
                    ExprResult initRes = ParseExpr(v.InitialValue, context, "string");
                    if (v.IsConst && v.CharLength > 0 && initRes.IsStringLiteral && initRes.RawStringValue != null)
                    {
                        string padded = initRes.RawStringValue.Length > v.CharLength
                            ? initRes.RawStringValue.Substring(0, v.CharLength)
                            : initRes.RawStringValue.PadRight(v.CharLength);
                        string lit = "\"" + padded.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\0", "\\0") + "\"";
                        v.IsEmitConst = true;
                        AppendIndented(sb, indent, (isStatic ? "public const " : "const ") + "string " + v.Name + " = " + lit + ";");
                    }
                    else
                    {
                        _usesRuntimeHelpers = true;
                        string strPrefix = (v.IsConst && isStatic) ? "public static readonly " : access;
                        AppendIndented(sb, indent, strPrefix + "string " + v.Name + " = AssignFixedString(" + initRes.Code + ", " + lenExpr + ");");
                    }
                }
                else
                {
                    AppendIndented(sb, indent, access + "string " + v.Name + " = new string(' ', " + lenExpr + ");");
                }
                return;
            }

            if (v.IsConst && !string.IsNullOrEmpty(v.InitialValue))
            {
                ExprResult initRes = ParseExpr(v.InitialValue, context, v.CSharpType);
                string initCode = GetExprParser().CoerceScalarForAssignment(initRes, v.CSharpType);
                bool canBeCSharpConst = !v.IsDerivedType && !v.IsComplex &&
                    (v.CSharpType == "int" || v.CSharpType == "double" || v.CSharpType == "float" || v.CSharpType == "bool" || v.CSharpType == "string") &&
                    ((v.CSharpType == "string" && v.IsAssumedCharLength && initRes.IsStringLiteral && initRes.RawStringValue != null) ||
                     IsConstantCSharpExpression(initCode, context));
                if (canBeCSharpConst)
                {
                    v.IsEmitConst = true;
                    string constPrefix = isStatic ? "public const " : "const ";
                    AppendIndented(sb, indent, constPrefix + typeName + " " + v.Name + " = " + initCode + ";");
                }
                else
                {
                    string roPrefix = isStatic ? "public static readonly " : string.Empty;
                    AppendIndented(sb, indent, roPrefix + typeName + " " + v.Name + " = " + initCode + ";");
                }
                return;
            }

            if (!string.IsNullOrEmpty(v.InitialValue))
            {
                string trimInit = v.InitialValue.Trim();
                if (trimInit.Equals("NULL()", StringComparison.OrdinalIgnoreCase) || trimInit.Equals("NULL", StringComparison.OrdinalIgnoreCase))
                {
                    string defInit = (v.IsDerivedType && !v.IsPointer && !v.IsAllocatable) ? (typeName + ".CreateDefault()") : ("default(" + typeName + ")");
                    AppendIndented(sb, indent, access + typeName + " " + v.Name + " = " + defInit + ";");
                    return;
                }
                ExprResult initRes = ParseExpr(v.InitialValue, context, v.CSharpType);
                string initCode = GetExprParser().CoerceScalarForAssignment(initRes, v.CSharpType);
                AppendIndented(sb, indent, access + typeName + " " + v.Name + " = " + initCode + ";");
            }
            else if (v.IsDerivedType && !v.IsPointer && !v.IsAllocatable && !v.IsProcedurePointer)
            {
                AppendIndented(sb, indent, access + typeName + " " + v.Name + " = " + typeName + ".CreateDefault();");
            }
            else
            {
                AppendIndented(sb, indent, access + typeName + " " + v.Name + " = default(" + typeName + ");");
            }
        }

        private bool HasAssumedShapeDimension(VariableInfo v)
        {
            return v.Dimensions == null || v.Dimensions.Any(d => string.IsNullOrEmpty(d.UpperBound) || d.UpperBound == "*" || d.UpperBound == ":");
        }

        private string BuildArrayAllocationExpression(VariableInfo v, SymbolContext context)
        {
            var lengths = new List<string>();
            foreach (var dim in v.Dimensions)
            {
                string upper = ExprIntDim(dim.UpperBound, context);
                string lower = ExprIntDim(dim.LowerBound, context);
                int lInt, uInt;
                if (lower == "1") lengths.Add(upper);
                else if (int.TryParse(lower, out lInt) && int.TryParse(upper, out uInt)) lengths.Add(Math.Max(0, uInt - lInt + 1).ToString());
                else lengths.Add("(" + upper + ") - (" + lower + ") + 1");
            }

            if (v.CSharpType == "string" && v.CharLength > 0 && lengths.Count >= 1 && lengths.Count <= 4)
            {
                _usesRuntimeHelpers = true;
                return "CreateFixedStringArray(" + string.Join(", ", lengths) + ", " + v.CharLength + ")";
            }

            if (v.IsDerivedType && lengths.Count >= 1 && lengths.Count <= 3)
            {
                _usesRuntimeHelpers = true;
                string elemQual = QualifyTypeForEmit(context, v.CSharpType);
                return "CreateDefaultArray(" + string.Join(", ", lengths) + ", () => " + elemQual + ".CreateDefault())";
            }

            return "new " + QualifyTypeForEmit(context, v.CSharpType) + "[" + string.Join(", ", lengths) + "]";
        }

        private List<string> BuildDataInitStatements(string clause, SymbolContext context)
        {
            var result = new List<string>();
            // Format: DATA var1, var2 /val1, val2/, var3 /val3/
            int i = 0;
            while (i < clause.Length)
            {
                while (i < clause.Length && (char.IsWhiteSpace(clause[i]) || clause[i] == ',')) i++;
                if (i >= clause.Length) break;

                int slash1 = FindTopLevelSlash(clause, i);
                if (slash1 < 0) break;
                string varPart = clause.Substring(i, slash1 - i).Trim();
                int slash2 = FindTopLevelSlash(clause, slash1 + 1);
                if (slash2 < 0) break;
                string valPart = clause.Substring(slash1 + 1, slash2 - slash1 - 1).Trim();
                i = slash2 + 1;

                var targets = FortranExpressionParser.SplitTopLevel(varPart, ',').Select(t => t.Trim()).Where(t => !string.IsNullOrEmpty(t)).ToList();
                var vals = ExpandDataRepeatValues(valPart);
                int vi = 0;
                foreach (string target in targets)
                {
                    if (vi >= vals.Count) break;
                    VariableInfo tv = context.ResolveVar(target);
                    if (tv != null && tv.IsArray)
                    {
                        var elems = new List<string>();
                        while (vi < vals.Count && elems.Count < 10000)
                        {
                            ExprResult r = ParseExpr(vals[vi++], context, tv.CSharpType);
                            elems.Add(GetExprParser().CoerceScalarForAssignment(r, tv.CSharpType));
                        }
                        if (tv.Rank == 1)
                            result.Add(tv.Name + " = new " + tv.CSharpType + "[] { " + string.Join(", ", elems) + " };");
                        else if (tv.Rank == 2 && tv.Dimensions != null && tv.Dimensions.Count == 2)
                        {
                            _usesRuntimeHelpers = true;
                            result.Add(tv.Name + " = Reshape2D(new " + tv.CSharpType + "[] { " + string.Join(", ", elems) + " }, " + ExprIntDim(tv.Dimensions[0].UpperBound, context) + ", " + ExprIntDim(tv.Dimensions[1].UpperBound, context) + ");");
                        }
                    }
                    else
                    {
                        string tType = context.ResolveExpressionElementType(target);
                        string lhs = Expr(target, context, null);
                        ExprResult rhs = ParseExpr(vals[vi++], context, tType);
                        result.Add(lhs + " = " + GetExprParser().CoerceScalarForAssignment(rhs, tType) + ";");
                    }
                }
            }
            return result;
        }

        private static int FindTopLevelSlash(string s, int start)
        {
            bool inS = false, inD = false;
            int p = 0;
            for (int i = start; i < s.Length; i++)
            {
                char c = s[i];
                if (inS) { if (c == '\'') { if (i + 1 < s.Length && s[i + 1] == '\'') { i++; continue; } inS = false; } }
                else if (inD) { if (c == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { i++; continue; } inD = false; } }
                else
                {
                    if (c == '\'') inS = true;
                    else if (c == '"') inD = true;
                    else if (c == '(') p++;
                    else if (c == ')') p = Math.Max(0, p - 1);
                    else if (c == '/' && p == 0) return i;
                }
            }
            return -1;
        }

        private static List<string> ExpandDataRepeatValues(string valPart)
        {
            var list = new List<string>();
            foreach (string raw in FortranExpressionParser.SplitTopLevel(valPart, ','))
            {
                string t = raw.Trim();
                if (string.IsNullOrEmpty(t)) continue;
                Match rm = Regex.Match(t, @"^(\d+)\s*\*\s*(.+)$");
                if (rm.Success && int.TryParse(rm.Groups[1].Value, out int count))
                {
                    string item = rm.Groups[2].Value.Trim();
                    for (int k = 0; k < Math.Min(count, 10000); k++) list.Add(item);
                }
                else list.Add(t);
            }
            return list;
        }

        private List<string> ConvertStatementLines(string line, SymbolContext context, string functionResultVar, Stack<BlockFrame> blockStack)
        {
            Match exitM = Regex.Match(line, @"^EXIT(?:\s+([A-Za-z_]\w*))?$", RegexOptions.IgnoreCase);
            if (exitM.Success)
            {
                if (exitM.Groups[1].Success)
                {
                    string lbl = exitM.Groups[1].Value;
                    if (blockStack != null && blockStack.Count > 0 && !string.Equals(blockStack.Peek().ConstructName, lbl, StringComparison.OrdinalIgnoreCase))
                        return new List<string> { "goto _ext_" + lbl.ToLowerInvariant() + ";" };
                }
                return new List<string> { "break;" };
            }

            Match cycM = Regex.Match(line, @"^CYCLE(?:\s+([A-Za-z_]\w*))?$", RegexOptions.IgnoreCase);
            if (cycM.Success)
            {
                if (cycM.Groups[1].Success)
                {
                    string lbl = cycM.Groups[1].Value;
                    if (blockStack != null && blockStack.Count > 0 && !string.Equals(blockStack.Peek().ConstructName, lbl, StringComparison.OrdinalIgnoreCase))
                        return new List<string> { "goto _cyc_" + lbl.ToLowerInvariant() + ";" };
                }
                return new List<string> { "continue;" };
            }

            Match errStopM = Regex.Match(line, @"^(ERROR\s+)?STOP(\s+.*)?$", RegexOptions.IgnoreCase);
            if (errStopM.Success)
                return new List<string> { errStopM.Groups[1].Success ? "Environment.Exit(1);" : "Environment.Exit(0);" };

            Match retM = Regex.Match(line, @"^RETURN(?:\s+(.+))?$", RegexOptions.IgnoreCase);
            if (retM.Success)
            {
                if (string.IsNullOrEmpty(functionResultVar) && retM.Groups[1].Success && int.TryParse(retM.Groups[1].Value.Trim(), out int altIdx))
                {
                    _usesRuntimeHelpers = true;
                    return new List<string> { "LastAltReturn = " + altIdx + ";", "return;" };
                }
                return new List<string> { string.IsNullOrEmpty(functionResultVar) ? "return;" : ("return " + functionResultVar + ";") };
            }

            // GOTO / GO TO
            Match gotoM = GotoRegex.Match(line);
            if (gotoM.Success)
                return new List<string> { "goto L" + gotoM.Groups[1].Value + ";" };

            Match cgotoM = ComputedGotoRegex.Match(line);
            if (cgotoM.Success)
            {
                var lbls = cgotoM.Groups[1].Value.Split(',').Select(x => x.Trim()).Where(x => !string.IsNullOrEmpty(x)).ToList();
                string idxExpr = Expr(cgotoM.Groups[2].Value, context, "int");
                var cases = new List<string>();
                for (int k = 0; k < lbls.Count; k++) cases.Add("case " + (k + 1) + ": goto L" + lbls[k] + ";");
                return new List<string> { "switch ((int)(" + idxExpr + ")) { " + string.Join(" ", cases) + " }" };
            }

            if (TryExtractKeywordControlStatement(line, "OPEN", out string ctrl, out string payload)) return BuildOpenStatements(ctrl, context);
            if (TryExtractKeywordControlStatement(line, "CLOSE", out ctrl, out payload)) return BuildCloseStatements(ctrl, context);
            if (TryExtractKeywordControlStatement(line, "INQUIRE", out ctrl, out payload)) return BuildInquireStatements(ctrl, context);
            if (TryExtractKeywordControlStatement(line, "WRITE", out ctrl, out payload)) return BuildWriteStatements(ctrl, payload, context);
            if (TryExtractKeywordControlStatement(line, "READ", out ctrl, out payload)) return BuildReadStatements(ctrl, payload, context);

            Match rfMatch = RewindFlushRegex.Match(line);
            if (rfMatch.Success)
            {
                _usesFileIoHelpers = true;
                string op = rfMatch.Groups[1].Value.ToUpperInvariant();
                var specs = ParseIoSpecifiers(rfMatch.Groups[2].Success ? rfMatch.Groups[2].Value : rfMatch.Groups[3].Value);
                string fn = op == "REWIND" ? "RewindUnit(" : (op == "FLUSH" ? "FlushUnit(" : (op == "BACKSPACE" ? "BackspaceUnit(" : "EndfileUnit("));
                return new List<string> { fn + Expr(GetIoSpecifier(specs, "UNIT", 0) ?? "0", context, "int") + ");" };
            }

            Match printMatch = PrintStmtRegex.Match(line);
            if (printMatch.Success)
                return BuildConsoleWriteStatements(printMatch.Groups[1].Value.Trim(), printMatch.Groups[2].Success ? printMatch.Groups[2].Value.Trim() : string.Empty, context, false);

            Match consoleReadMatch = ListDirectedConsoleReadRegex.Match(line);
            if (consoleReadMatch.Success)
                return BuildConsoleReadStatements(consoleReadMatch.Groups[1].Value.Trim(), context);

            Match allocMatch = AllocateRegex.Match(line);
            if (allocMatch.Success)
            {
                var stmts = new List<string>();
                var pre = new List<string>();
                string statVar = null;
                string sourceExpr = null;

                foreach (string rawSpec in FortranExpressionParser.SplitTopLevel(allocMatch.Groups[1].Value, ','))
                {
                    string spec = rawSpec.Trim();
                    Match sm = Regex.Match(spec, @"^STAT\s*=\s*(.+)$", RegexOptions.IgnoreCase);
                    if (sm.Success) { statVar = Expr(sm.Groups[1].Value.Trim(), context, "int", pre); continue; }
                    if (Regex.IsMatch(spec, @"^(ERRMSG|MOLD)\s*=", RegexOptions.IgnoreCase)) continue;
                    Match srcm = Regex.Match(spec, @"^SOURCE\s*=\s*(.+)$", RegexOptions.IgnoreCase);
                    if (srcm.Success) { sourceExpr = Expr(srcm.Groups[1].Value.Trim(), context, null, pre); continue; }

                    if (GetExprParser().TryParseAllocateSpec(spec, context, pre, out string targetCsExpr, out VariableInfo targetVar, out _))
                    {
                        stmts.Add(targetCsExpr + " = " + (sourceExpr != null ? sourceExpr : BuildArrayAllocationExpression(targetVar, context)) + ";");
                    }
                    else
                    {
                        // Scalar ALLOCATE(TYPE :: ptr) or simple allocate(var)
                        string typeSpec = null;
                        string stripped = spec;
                        int dblColon = spec.IndexOf("::", StringComparison.Ordinal);
                        if (dblColon > 0)
                        {
                            typeSpec = spec.Substring(0, dblColon).Trim();
                            stripped = spec.Substring(dblColon + 2).Trim();
                        }
                        ExprResult allocRes = ParseExpr(stripped, context, null, pre, false);
                        if (sourceExpr != null)
                        {
                            stmts.Add(allocRes.Code + " = " + sourceExpr + ";");
                        }
                        else if (!string.IsNullOrEmpty(typeSpec))
                        {
                            Match charAllocM = Regex.Match(typeSpec, @"^CHARACTER\s*(?:\(\s*(?:LEN\s*=\s*)?([^)]+)\)|\*\s*(\w+))?$", RegexOptions.IgnoreCase);
                            if (charAllocM.Success)
                            {
                                string lenRaw = charAllocM.Groups[1].Success ? charAllocM.Groups[1].Value.Trim() : (charAllocM.Groups[2].Success ? charAllocM.Groups[2].Value.Trim() : string.Empty);
                                if (!string.IsNullOrEmpty(lenRaw) && lenRaw != "*" && lenRaw != ":")
                                    stmts.Add(allocRes.Code + " = new string(' ', " + ExprIntDim(lenRaw, context, pre) + ");");
                                else
                                    stmts.Add(allocRes.Code + " = string.Empty;");
                            }
                            else
                            {
                                string baseTs = Regex.Replace(typeSpec, @"\([^)]*\)", string.Empty).Trim();
                                string csAllocType = MapFortranType(baseTs, null, out bool isAllocDerived);
                                string qualAllocType = QualifyTypeForEmit(context, csAllocType);
                                if (isAllocDerived) stmts.Add(allocRes.Code + " = " + qualAllocType + ".CreateDefault();");
                                else stmts.Add(allocRes.Code + " = default(" + qualAllocType + ");");
                            }
                        }
                        else if (!string.IsNullOrEmpty(allocRes.ElementType) && context.ResolveType(allocRes.ElementType) != null)
                        {
                            string qualAllocType = QualifyTypeForEmit(context, allocRes.ElementType);
                            stmts.Add(allocRes.Code + " = " + qualAllocType + ".CreateDefault();");
                        }
                        else if (allocRes.ElementType == "string")
                        {
                            stmts.Add(allocRes.Code + " = string.Empty;");
                        }
                        else
                        {
                            stmts.Add("// ALLOCATE " + allocRes.Code);
                        }
                    }
                }
                if (!string.IsNullOrEmpty(statVar)) stmts.Add(statVar + " = 0;");
                pre.AddRange(stmts);
                if (pre.Count > 0) return pre;
            }

            Match deallocMatch = DeallocateRegex.Match(line);
            if (deallocMatch.Success)
            {
                var stmts = new List<string>();
                var pre = new List<string>();
                foreach (string rawPart in FortranExpressionParser.SplitTopLevel(deallocMatch.Groups[1].Value, ','))
                {
                    string part = rawPart.Trim();
                    Match sm = Regex.Match(part, @"^STAT\s*=\s*(.+)$", RegexOptions.IgnoreCase);
                    if (sm.Success) stmts.Add(Expr(sm.Groups[1].Value.Trim(), context, "int", pre) + " = 0;");
                    else if (!Regex.IsMatch(part, @"^ERRMSG\s*=", RegexOptions.IgnoreCase))
                        stmts.Add(Expr(part, context, null, pre) + " = null;");
                }
                pre.AddRange(stmts);
                return pre;
            }

            Match nullMatch = NullifyRegex.Match(line);
            if (nullMatch.Success)
            {
                var stmts = new List<string>();
                foreach (string rawPart in FortranExpressionParser.SplitTopLevel(nullMatch.Groups[1].Value, ','))
                    stmts.Add(Expr(rawPart.Trim(), context) + " = null;");
                return stmts;
            }

            if (TryParseCallStatement(line, out string callTarget, out string callArgs))
                return BuildCallStatements(callTarget, callArgs, context);

            // Pointer assignment: ptr => target
            int arrowIdx = FindTopLevelPointerArrow(line);
            if (arrowIdx > 0)
            {
                string lhs = Expr(line.Substring(0, arrowIdx).Trim(), context);
                string rhs = Expr(line.Substring(arrowIdx + 2).Trim(), context);
                return new List<string> { lhs + " = " + rhs + ";" };
            }

            int eqIndex = FortranExpressionParser.FindAssignmentEquals(line);
            if (eqIndex > 0)
            {
                string rawLhs = line.Substring(0, eqIndex).Trim();
                string rawRhs = line.Substring(eqIndex + 1).Trim();
                var preamble = new List<string>();

                if (GetExprParser().TryParseSliceAssignment(rawLhs, rawRhs, context, preamble, out string sliceStmt))
                {
                    preamble.Add(sliceStmt);
                    return preamble;
                }

                ExprResult lhsRes = ParseExpr(rawLhs, context, null, preamble, false);
                if (lhsRes.IsArrayMemberProjection)
                {
                    ExprResult rhsProj = ParseExpr(rawRhs, context, lhsRes.ElementType, preamble, true);
                    bool fieldIsArr = lhsRes.ResolvedVar != null && lhsRes.ResolvedVar.IsArray;
                    string valProj = GetExprParser().CoerceScalarForAssignment(rhsProj, lhsRes.ElementType);
                    if (lhsRes.ElementType == "string" && lhsRes.ArrayMemberCharLen > 0 && !rhsProj.IsArray)
                    {
                        _usesRuntimeHelpers = true;
                        valProj = "AssignFixedString(" + valProj + ", " + lhsRes.ArrayMemberCharLen + ")";
                    }
                    string arrExpr = lhsRes.ArrayMemberBase;
                    Func<string, string, string> assignExpr = (lhsField, rhsVal) =>
                    {
                        if (fieldIsArr && !rhsProj.IsArray)
                        {
                            _usesRuntimeHelpers = true;
                            return "ArrayFill(" + lhsField + ", " + rhsVal + ");";
                        }
                        return lhsField + " = " + rhsVal + ";";
                    };
                    if (lhsRes.ArrayMemberRank <= 1)
                    {
                        string iv = "_pi" + (_tempVarCounter++);
                        string rhsIndexed = (!fieldIsArr && rhsProj.IsArray) ? (rhsProj.Code + "[" + iv + "]") : valProj;
                        preamble.Add("if (" + arrExpr + " != null) for (int " + iv + " = 0; " + iv + " < " + arrExpr + ".Length; " + iv + "++) " + assignExpr(arrExpr + "[" + iv + "]." + lhsRes.ArrayMemberField, rhsIndexed));
                    }
                    else
                    {
                        string i0 = "_pi" + (_tempVarCounter++);
                        string i1 = "_pi" + (_tempVarCounter++);
                        string rhsIndexed = (!fieldIsArr && rhsProj.IsArray) ? (rhsProj.Code + "[" + i0 + ", " + i1 + "]") : valProj;
                        preamble.Add("if (" + arrExpr + " != null) for (int " + i0 + " = 0; " + i0 + " < " + arrExpr + ".GetLength(0); " + i0 + "++) for (int " + i1 + " = 0; " + i1 + " < " + arrExpr + ".GetLength(1); " + i1 + "++) " + assignExpr(arrExpr + "[" + i0 + ", " + i1 + "]." + lhsRes.ArrayMemberField, rhsIndexed));
                    }
                    return preamble;
                }
                if (lhsRes.IsArray)
                {
                    if (Regex.IsMatch(rawRhs, @"^0(?:\.0*)?(?:[DdEe][+-]?\d+)?$"))
                    {
                        _usesRuntimeHelpers = true;
                        preamble.Add("ClearArray(" + lhsRes.Code + ");");
                        return preamble;
                    }
                    ExprResult rhsRes = ParseExpr(rawRhs, context, lhsRes.ElementType, preamble, true);
                    _usesRuntimeHelpers = true;
                    if (!rhsRes.IsArray)
                    {
                        string valCode = GetExprParser().CoerceScalarForAssignment(rhsRes, lhsRes.ElementType);
                        preamble.Add("ArrayFill(" + lhsRes.Code + ", " + valCode + ");");
                    }
                    else
                    {
                        preamble.Add(lhsRes.Code + " = CopyOrAssign(" + lhsRes.Code + ", " + rhsRes.Code + ");");
                    }
                    return preamble;
                }

                ExprResult rhsScalar = ParseExpr(rawRhs, context, lhsRes.ElementType, preamble, true);
                string rhsFinal = GetExprParser().CoerceScalarForAssignment(rhsScalar, lhsRes.ElementType);

                if (lhsRes.ElementType == "string" && lhsRes.ResolvedVar != null &&
                    (lhsRes.ResolvedVar.CharLength > 0 || lhsRes.ResolvedVar.IsAssumedCharLength || !string.IsNullOrEmpty(lhsRes.ResolvedVar.CharLengthExpr)))
                {
                    string lenExpr = GetExprParser().GetFixedLengthExpression(context, lhsRes.ResolvedVar, lhsRes.Code, preamble);
                    if (!string.IsNullOrEmpty(lenExpr))
                    {
                        _usesRuntimeHelpers = true;
                        rhsFinal = "AssignFixedString(" + rhsFinal + ", " + lenExpr + ")";
                    }
                }

                if (lhsRes.IsDerivedType && rhsScalar.IsDerivedType && !lhsRes.IsArray && !rhsScalar.IsArray &&
                    !string.Equals(lhsRes.ElementType, rhsScalar.ElementType, StringComparison.OrdinalIgnoreCase))
                {
                    DerivedTypeInfo lhsDt = context.ResolveType(lhsRes.ElementType);
                    DerivedTypeInfo rhsDt = context.ResolveType(rhsScalar.ElementType);
                    if (lhsDt != null && rhsDt != null)
                    {
                        foreach (var lf in lhsDt.Fields)
                        {
                            var rf = rhsDt.Fields.FirstOrDefault(x => string.Equals(x.Name, lf.Name, StringComparison.OrdinalIgnoreCase));
                            if (rf != null && rf.IsArray == lf.IsArray && rf.Rank == lf.Rank && rf.CSharpType == lf.CSharpType)
                                preamble.Add(lhsRes.Code + "." + lf.Name + " = " + rhsScalar.Code + "." + rf.Name + ";");
                        }
                        return preamble;
                    }
                }

                preamble.Add(lhsRes.Code + " = " + rhsFinal + ";");
                return preamble;
            }

            return new List<string> { "// TODO [UNSUPPORTED FORTRAN]: " + line };
        }

        private static int FindTopLevelPointerArrow(string s)
        {
            int p = 0, b = 0;
            bool inS = false, inD = false;
            for (int i = 0; i < s.Length - 1; i++)
            {
                char c = s[i];
                if (inS) { if (c == '\'') { if (i + 1 < s.Length && s[i + 1] == '\'') { i++; continue; } inS = false; } }
                else if (inD) { if (c == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { i++; continue; } inD = false; } }
                else
                {
                    if (c == '\'') inS = true;
                    else if (c == '"') inD = true;
                    else if (c == '(') p++;
                    else if (c == ')') p = Math.Max(0, p - 1);
                    else if (c == '[') b++;
                    else if (c == ']') b = Math.Max(0, b - 1);
                    else if (c == '=' && s[i + 1] == '>' && p == 0 && b == 0) return i;
                }
            }
            return -1;
        }

        private bool TryExtractKeywordControlStatement(string line, string keyword, out string controlList, out string trailingPayload)
        {
            controlList = null; trailingPayload = string.Empty;
            if (!Regex.IsMatch(line, @"^" + keyword + @"\s*\(", RegexOptions.IgnoreCase)) return false;
            int openIdx = line.IndexOf('(');
            int closeIdx = FortranExpressionParser.FindMatchingParen(line, openIdx);
            if (closeIdx <= openIdx) return false;
            controlList = line.Substring(openIdx + 1, closeIdx - openIdx - 1).Trim();
            trailingPayload = line.Substring(closeIdx + 1).Trim();
            if (trailingPayload.StartsWith(",")) trailingPayload = trailingPayload.Substring(1).Trim();
            return true;
        }

        private Dictionary<string, string> ParseIoSpecifiers(string controlList)
        {
            var specs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string work = controlList.Trim();
            // DEC Fortran direct-access shorthand: READ(30'IREC) or WRITE(NUNIT'IREC, ...)
            Match decRecM = Regex.Match(work, @"^(\d+|[A-Za-z_][A-Za-z0-9_$]*)\s*'\s*([^,'""]+)(?:\s*,\s*(.*))?$", RegexOptions.IgnoreCase);
            if (decRecM.Success &&
                !string.Equals(decRecM.Groups[1].Value, "B", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(decRecM.Groups[1].Value, "O", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(decRecM.Groups[1].Value, "Z", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(decRecM.Groups[1].Value, "X", StringComparison.OrdinalIgnoreCase))
            {
                specs["UNIT"] = decRecM.Groups[1].Value.Trim();
                specs["REC"] = decRecM.Groups[2].Value.Trim();
                work = decRecM.Groups[3].Success ? decRecM.Groups[3].Value.Trim() : string.Empty;
            }
            int posIndex = specs.ContainsKey("UNIT") ? 1 : 0;
            foreach (string rawPart in FortranExpressionParser.SplitTopLevel(work, ','))
            {
                string part = rawPart.Trim();
                if (string.IsNullOrEmpty(part)) continue;
                int eqIdx = FortranExpressionParser.FindAssignmentEquals(part);
                if (eqIdx > 0) specs[part.Substring(0, eqIdx).Trim().ToUpperInvariant()] = part.Substring(eqIdx + 1).Trim();
                else specs["__POS" + (posIndex++)] = part;
            }
            return specs;
        }

        private string GetIoSpecifier(Dictionary<string, string> specs, string key, int posFallback)
        {
            if (specs.TryGetValue(key, out string val)) return val;
            if (posFallback >= 0 && specs.TryGetValue("__POS" + posFallback, out val)) return val;
            return null;
        }

        private List<string> BuildOpenStatements(string controlList, SymbolContext context)
        {
            _usesFileIoHelpers = true;
            var specs = ParseIoSpecifiers(controlList);
            var pre = new List<string>();
            string unitExpr = Expr(GetIoSpecifier(specs, "UNIT", 0) ?? "0", context, "int", pre);
            string fileRaw = GetIoSpecifier(specs, "FILE", 1);
            string fileExpr = string.IsNullOrEmpty(fileRaw) ? "string.Empty" : Expr(fileRaw, context, "string", pre);
            string statusRaw = GetIoSpecifier(specs, "STATUS", -1);
            string actionRaw = GetIoSpecifier(specs, "ACTION", -1);
            string posRaw = GetIoSpecifier(specs, "POSITION", -1);
            string formRaw = GetIoSpecifier(specs, "FORM", -1);
            string accessRaw = GetIoSpecifier(specs, "ACCESS", -1);
            string reclRaw = GetIoSpecifier(specs, "RECL", -1);

            string statusExpr = string.IsNullOrEmpty(statusRaw) ? "\"UNKNOWN\"" : Expr(statusRaw, context, "string", pre);
            string actionExpr = string.IsNullOrEmpty(actionRaw) ? "\"READWRITE\"" : Expr(actionRaw, context, "string", pre);
            string posExpr = string.IsNullOrEmpty(posRaw) ? "\"ASIS\"" : Expr(posRaw, context, "string", pre);
            string formExpr = string.IsNullOrEmpty(formRaw) ? "\"FORMATTED\"" : Expr(formRaw, context, "string", pre);
            string accessExpr = string.IsNullOrEmpty(accessRaw) ? "\"SEQUENTIAL\"" : Expr(accessRaw, context, "string", pre);
            string reclExpr = string.IsNullOrEmpty(reclRaw) ? "0" : Expr(reclRaw, context, "int", pre);
            string iostatRaw = GetIoSpecifier(specs, "IOSTAT", -1);
            string errLabel = GetIoSpecifier(specs, "ERR", -1);

            if (!string.IsNullOrEmpty(iostatRaw))
            {
                string iosExpr = Expr(iostatRaw, context, "int", pre);
                pre.Add("OpenUnit(" + unitExpr + ", " + fileExpr + ", " + statusExpr + ", " + actionExpr + ", " + posExpr + ", " + formExpr + ", out " + iosExpr + ", " + accessExpr + ", " + reclExpr + ");");
                if (!string.IsNullOrEmpty(errLabel)) pre.Add("if (" + iosExpr + " != 0) goto L" + errLabel.Trim() + ";");
            }
            else if (!string.IsNullOrEmpty(errLabel))
            {
                string tempIos = "_ios" + (_tempVarCounter++);
                pre.Add("int " + tempIos + ";");
                pre.Add("OpenUnit(" + unitExpr + ", " + fileExpr + ", " + statusExpr + ", " + actionExpr + ", " + posExpr + ", " + formExpr + ", out " + tempIos + ", " + accessExpr + ", " + reclExpr + ");");
                pre.Add("if (" + tempIos + " != 0) goto L" + errLabel.Trim() + ";");
            }
            else
            {
                pre.Add("OpenUnit(" + unitExpr + ", " + fileExpr + ", " + statusExpr + ", " + actionExpr + ", " + posExpr + ", " + formExpr + ", " + accessExpr + ", " + reclExpr + ");");
            }
            return pre;
        }

        private List<string> BuildCloseStatements(string controlList, SymbolContext context)
        {
            _usesFileIoHelpers = true;
            var specs = ParseIoSpecifiers(controlList);
            var pre = new List<string>();
            string unitExpr = Expr(GetIoSpecifier(specs, "UNIT", 0) ?? "0", context, "int", pre);
            string iostatRaw = GetIoSpecifier(specs, "IOSTAT", -1);
            if (!string.IsNullOrEmpty(iostatRaw))
                pre.Add("CloseUnit(" + unitExpr + ", out " + Expr(iostatRaw, context, "int", pre) + ");");
            else
                pre.Add("CloseUnit(" + unitExpr + ");");
            return pre;
        }

        private List<string> BuildInquireStatements(string controlList, SymbolContext context)
        {
            _usesFileIoHelpers = true;
            var specs = ParseIoSpecifiers(controlList);
            var stmts = new List<string>();
            string fileRaw = GetIoSpecifier(specs, "FILE", -1), unitRaw = GetIoSpecifier(specs, "UNIT", 0);
            string existRaw = GetIoSpecifier(specs, "EXIST", -1), openedRaw = GetIoSpecifier(specs, "OPENED", -1);
            string numberRaw = GetIoSpecifier(specs, "NUMBER", -1), nameRaw = GetIoSpecifier(specs, "NAME", -1);
            string namedRaw = GetIoSpecifier(specs, "NAMED", -1), sizeRaw = GetIoSpecifier(specs, "SIZE", -1);
            string iostatRaw = GetIoSpecifier(specs, "IOSTAT", -1);

            if (!string.IsNullOrEmpty(fileRaw))
            {
                string fe = Expr(fileRaw, context, "string", stmts);
                if (!string.IsNullOrEmpty(existRaw)) stmts.Add(Expr(existRaw, context, "bool", stmts) + " = File.Exists((" + fe + ").Trim());");
                if (!string.IsNullOrEmpty(openedRaw)) stmts.Add(Expr(openedRaw, context, "bool", stmts) + " = IsFileOpened(" + fe + ");");
                if (!string.IsNullOrEmpty(numberRaw)) stmts.Add(Expr(numberRaw, context, "int", stmts) + " = GetUnitForFile(" + fe + ");");
                if (!string.IsNullOrEmpty(sizeRaw)) stmts.Add(Expr(sizeRaw, context, "int", stmts) + " = GetFileSize(" + fe + ");");
            }
            else if (!string.IsNullOrEmpty(unitRaw))
            {
                string ue = Expr(unitRaw, context, "int", stmts);
                if (!string.IsNullOrEmpty(existRaw)) stmts.Add(Expr(existRaw, context, "bool", stmts) + " = (" + ue + " >= 0);");
                if (!string.IsNullOrEmpty(openedRaw)) stmts.Add(Expr(openedRaw, context, "bool", stmts) + " = IsUnitOpened(" + ue + ");");
                if (!string.IsNullOrEmpty(nameRaw)) stmts.Add(Expr(nameRaw, context, "string", stmts) + " = GetFileNameForUnit(" + ue + ");");
                if (!string.IsNullOrEmpty(namedRaw)) stmts.Add(Expr(namedRaw, context, "bool", stmts) + " = !string.IsNullOrEmpty(GetFileNameForUnit(" + ue + "));");
                if (!string.IsNullOrEmpty(sizeRaw)) stmts.Add(Expr(sizeRaw, context, "int", stmts) + " = GetUnitFileSize(" + ue + ");");
            }
            if (!string.IsNullOrEmpty(iostatRaw)) stmts.Add(Expr(iostatRaw, context, "int", stmts) + " = 0;");
            if (stmts.Count == 0) stmts.Add("// INQUIRE(" + controlList + ")");
            return stmts;
        }

        private string ConvertIoOutputItems(string payload, SymbolContext context, List<string> preamble, out bool hasImpliedDo)
        {
            hasImpliedDo = false;
            var converted = new List<string>();
            foreach (string rawItem in FortranExpressionParser.SplitTopLevel(payload, ','))
            {
                string t = rawItem.Trim();
                if (string.IsNullOrEmpty(t)) continue;
                if (TryExpandWriteImpliedDo(t, context, preamble, out string impliedCode))
                {
                    hasImpliedDo = true;
                    converted.Add(impliedCode);
                }
                else
                {
                    ExprResult res = ParseExpr(t, context, null, preamble, true);
                    if (res.IsArray) hasImpliedDo = true;
                    converted.Add(res.Code);
                }
            }
            if (converted.Count == 0) return string.Empty;
            if (hasImpliedDo)
            {
                _usesRuntimeHelpers = true;
                return "FlattenIo(" + string.Join(", ", converted) + ")";
            }
            return "new object[] { " + string.Join(", ", converted) + " }";
        }

        private bool TryExpandWriteImpliedDo(string rawItem, SymbolContext context, List<string> preamble, out string exprCode)
        {
            exprCode = null;
            if (!rawItem.StartsWith("(") || FortranExpressionParser.FindMatchingParen(rawItem, 0) != rawItem.Length - 1)
                return false;
            string inner = rawItem.Substring(1, rawItem.Length - 2).Trim();
            List<string> parts = FortranExpressionParser.SplitTopLevel(inner, ',');
            if (parts.Count < 3) return false;

            // Find the loop control `var = start` (either parts[parts.Count - 2] or parts[parts.Count - 3] when step is present)
            int ctrlIdx = -1;
            int eqIdx = -1;
            for (int candidate = parts.Count - 2; candidate >= Math.Max(1, parts.Count - 3); candidate--)
            {
                int eq = FortranExpressionParser.FindAssignmentEquals(parts[candidate]);
                if (eq > 0 && Regex.IsMatch(parts[candidate].Substring(0, eq).Trim(), @"^[A-Za-z_][A-Za-z0-9_$]*$"))
                {
                    ctrlIdx = candidate;
                    eqIdx = eq;
                    break;
                }
            }
            if (ctrlIdx <= 0) return false;

            string loopVarRaw = parts[ctrlIdx].Substring(0, eqIdx).Trim();
            string loopVar = "_iv" + (_tempVarCounter++) + "_" + FortranIdentifierHelper.UnescapeIdentifier(FortranIdentifierHelper.SanitizeIdentifier(loopVarRaw));
            string startCode = Expr(parts[ctrlIdx].Substring(eqIdx + 1).Trim(), context, "int", preamble);
            string endCode = Expr(parts[ctrlIdx + 1].Trim(), context, "int", preamble);
            string stepCode = (ctrlIdx + 2 < parts.Count) ? Expr(parts[ctrlIdx + 2].Trim(), context, "int", preamble) : "1";

            var loopLocals = new Dictionary<string, VariableInfo>(context.LocalVars, StringComparer.OrdinalIgnoreCase);
            loopLocals[loopVarRaw] = new VariableInfo { RawName = loopVarRaw, Name = loopVar, CSharpType = "int" };
            var loopCtx = new SymbolContext(
                context.SourceFilePath, context.CurrentNamespace, context.CurrentClass, context.CurrentModule,
                loopLocals, context.ModuleVars, context.CommonVars, context.Types, context.VisibleSubroutines,
                context.GenericInterfaces, context.SymbolAliases, context.ImportedCanonicalNames, context.FormatLabels);
            loopCtx.ParentContext = context;
            loopCtx.GenericOperators = context.GenericOperators;
            loopCtx.AbstractInterfaces = context.AbstractInterfaces;
            loopCtx.VisibleVarOwners = context.VisibleVarOwners;
            loopCtx.VisibleSubroutineOwners = context.VisibleSubroutineOwners;
            loopCtx.VisibleTypeOwners = context.VisibleTypeOwners;
            loopCtx.VisibleGenericOwners = context.VisibleGenericOwners;
            loopCtx.FunctionResultFortranName = context.FunctionResultFortranName;
            loopCtx.FunctionResultCSharpName = context.FunctionResultCSharpName;
            loopCtx.FunctionResultElementType = context.FunctionResultElementType;
            loopCtx.FunctionResultVar = context.FunctionResultVar;
            loopCtx.HasImplicitNone = context.HasImplicitNone;

            var bodyParts = parts.Take(ctrlIdx).Select(p =>
            {
                if (TryExpandWriteImpliedDo(p.Trim(), loopCtx, null, out string nested)) return nested;
                return ParseExpr(p.Trim(), loopCtx, null, null, true).Code;
            }).ToList();

            string selectorBody = bodyParts.Count == 1
                ? ("(object)(" + bodyParts[0] + ")")
                : ("new object[] { " + string.Join(", ", bodyParts) + " }");

            _usesRuntimeHelpers = true;
            exprCode = "ImpliedDo(" + startCode + ", " + endCode + ", " + stepCode + ", " + loopVar + " => " + selectorBody + ")";
            return true;
        }

        private List<string> BuildWriteStatements(string controlList, string payload, SymbolContext context)
        {
            var specs = ParseIoSpecifiers(controlList);
            string unitRaw = (GetIoSpecifier(specs, "UNIT", 0) ?? "*").Trim();
            string fmtRaw = (GetIoSpecifier(specs, "FMT", 1) ?? "*").Trim();
            string iostatRaw = GetIoSpecifier(specs, "IOSTAT", -1);
            string advanceRaw = GetIoSpecifier(specs, "ADVANCE", -1);
            bool noAdvance = !string.IsNullOrEmpty(advanceRaw) && advanceRaw.IndexOf("NO", StringComparison.OrdinalIgnoreCase) >= 0;

            if (unitRaw == "*" || unitRaw == "6")
            {
                var stmts = BuildConsoleWriteStatements(fmtRaw, payload, context, noAdvance);
                if (!string.IsNullOrEmpty(iostatRaw)) stmts.Add(Expr(iostatRaw, context, "int") + " = 0;");
                return stmts;
            }

            _usesFileIoHelpers = true;
            var pre = new List<string>();
            string argsArray = ConvertIoOutputItems(payload, context, pre, out _);
            string resolvedFmtExpr = ResolveFormatExpression(fmtRaw, context);
            bool isListDirected = fmtRaw == "*";

            // Internal string / substring write
            if (GetExprParser().TryParseStringWriteTarget(unitRaw, context, pre, out string strTarget, out string s1, out string e1, out string lenExpr, out bool isSub))
            {
                string formattedExpr = isListDirected
                    ? ("FormatListDirected(" + argsArray + ")")
                    : ("FormatFortranRecord(" + resolvedFmtExpr + (string.IsNullOrEmpty(argsArray) ? string.Empty : (", " + argsArray)) + ")");
                if (isSub)
                {
                    _usesRuntimeHelpers = true;
                    string lenArg = !string.IsNullOrEmpty(lenExpr) ? (", " + lenExpr) : string.Empty;
                    pre.Add(strTarget + " = SetSubstring(" + strTarget + ", " + s1 + ", " + e1 + ", " + formattedExpr + lenArg + ");");
                }
                else
                {
                    if (!string.IsNullOrEmpty(lenExpr))
                    {
                        _usesRuntimeHelpers = true;
                        formattedExpr = "AssignFixedString(" + formattedExpr + ", " + lenExpr + ")";
                    }
                    pre.Add(strTarget + " = " + formattedExpr + ";");
                }
                if (!string.IsNullOrEmpty(iostatRaw)) pre.Add(Expr(iostatRaw, context, "int", pre) + " = 0;");
                return pre;
            }

            // Unformatted sequential binary write
            bool isUnformattedWrite = !specs.ContainsKey("FMT") && !specs.ContainsKey("__POS1");
            if (isUnformattedWrite)
            {
                var binArgs = new List<string> { Expr(unitRaw, context, "int", pre) };
                if (!string.IsNullOrEmpty(iostatRaw)) binArgs.Add("out " + Expr(iostatRaw, context, "int", pre));
                if (!string.IsNullOrEmpty(argsArray)) binArgs.Add(argsArray);
                pre.Add("WriteUnformattedRecord(" + string.Join(", ", binArgs) + ");");
                return pre;
            }

            string unitExpr = Expr(unitRaw, context, "int", pre);
            string iosArg = string.IsNullOrEmpty(iostatRaw) ? string.Empty : ("out " + Expr(iostatRaw, context, "int", pre));
            var callArgs = new List<string> { unitExpr };
            if (!isListDirected) callArgs.Add(resolvedFmtExpr);
            if (!string.IsNullOrEmpty(iosArg)) callArgs.Add(iosArg);
            if (!string.IsNullOrEmpty(argsArray)) callArgs.Add(argsArray);
            string writeFn = isListDirected ? "WriteLineToUnit(" : (noAdvance ? "WriteFormattedInlineToUnit(" : "WriteFormattedToUnit(");
            pre.Add(writeFn + string.Join(", ", callArgs) + ");");
            return pre;
        }

        private List<string> BuildConsoleWriteStatements(string fmtRaw, string payload, SymbolContext context, bool noAdvance)
        {
            var pre = new List<string>();
            if (fmtRaw == "*" || string.IsNullOrEmpty(fmtRaw))
            {
                string argsArray = ConvertIoOutputItems(payload, context, pre, out bool hasImplied);
                string writeCall = noAdvance ? "Console.Write(" : "Console.WriteLine(";
                if (string.IsNullOrEmpty(argsArray)) pre.Add(writeCall + ");");
                else if (hasImplied)
                {
                    _usesFileIoHelpers = true;
                    pre.Add(writeCall + "FormatListDirected(" + argsArray + "));");
                }
                else pre.Add(writeCall + "string.Join(\" \", " + argsArray + "));");
                return pre;
            }
            _usesFileIoHelpers = true;
            string fmtArgs = ConvertIoOutputItems(payload, context, pre, out _);
            string commaArgs = string.IsNullOrEmpty(fmtArgs) ? string.Empty : (", " + fmtArgs);
            string conCall = noAdvance ? "Console.Write(" : "Console.WriteLine(";
            pre.Add(conCall + "FormatFortranRecord(" + ResolveFormatExpression(fmtRaw, context) + commaArgs + "));");
            return pre;
        }

        private List<string> BuildReadStatements(string controlList, string payload, SymbolContext context)
        {
            var specs = ParseIoSpecifiers(controlList);
            string unitRaw = (GetIoSpecifier(specs, "UNIT", 0) ?? "*").Trim();
            string fmtRaw = (GetIoSpecifier(specs, "FMT", 1) ?? "*").Trim();
            string iostatRaw = GetIoSpecifier(specs, "IOSTAT", -1);
            string endLabel = GetIoSpecifier(specs, "END", -1), errLabel = GetIoSpecifier(specs, "ERR", -1);

            if (unitRaw == "*" || unitRaw == "5") return BuildConsoleReadStatements(payload, context);

            _usesFileIoHelpers = true;
            var lines = new List<string>();
            string iosExpr;
            if (!string.IsNullOrEmpty(iostatRaw)) iosExpr = Expr(iostatRaw, context, "int", lines);
            else { iosExpr = "_ios" + (_tempVarCounter++); lines.Add("int " + iosExpr + ";"); }

            var rawTargets = FortranExpressionParser.SplitTopLevel(payload, ',').Select(v => v.Trim()).Where(v => !string.IsNullOrEmpty(v)).ToList();
            var expandedTargets = ExpandReadImpliedDoTargets(rawTargets);

            if (GetExprParser().TryParseStringWriteTarget(unitRaw, context, lines, out string strUnitExpr, out _, out _, out _, out _))
            {
                string recVar = "_rec" + (_tempVarCounter++);
                lines.Add("string[] " + recVar + " = SplitRecordTokens(" + Expr(unitRaw, context, "string", lines) + ");");
                lines.Add(iosExpr + " = 0;");
                EmitReadTargetAssignments(lines, expandedTargets, recVar, context);
                return lines;
            }

            string unitExpr = Expr(unitRaw, context, "int", lines);
            if (expandedTargets.Count == 0)
            {
                lines.Add("ReadLineFromUnit(" + unitExpr + ", out " + iosExpr + ");");
                AppendReadBranchHandlers(lines, iosExpr, endLabel, errLabel);
                return lines;
            }

            if (expandedTargets.Count == 1 && (IsCharacterLineFormat(fmtRaw, context) || (fmtRaw != "*" && context.ResolveExpressionElementType(expandedTargets[0]) == "string")))
            {
                string rtRaw = expandedTargets[0].Trim();
                int slOpen = -1;
                if (rtRaw.EndsWith(")"))
                {
                    int d = 0; bool inS = false, inD = false;
                    for (int ci = rtRaw.Length - 1; ci >= 0; ci--)
                    {
                        char c = rtRaw[ci];
                        if (inS) { if (c == '\'') inS = false; }
                        else if (inD) { if (c == '"') inD = false; }
                        else if (c == '\'') inS = true;
                        else if (c == '"') inD = true;
                        else if (c == ')') d++;
                        else if (c == '(') { d--; if (d == 0) { slOpen = ci; break; } }
                    }
                }
                bool handledSubstr = false;
                if (slOpen > 0)
                {
                    string baseRaw = rtRaw.Substring(0, slOpen).Trim();
                    string innerRaw = rtRaw.Substring(slOpen + 1, rtRaw.Length - slOpen - 2);
                    var sliceParts = FortranExpressionParser.SplitTopLevel(innerRaw, ':');
                    if (sliceParts.Count == 2 && context.ResolveExpressionElementType(baseRaw) == "string")
                    {
                        string targetCode = Expr(baseRaw, context, "string", lines);
                        string sPart = sliceParts[0].Trim();
                        string ePart = sliceParts[1].Trim();
                        string sExpr = string.IsNullOrEmpty(sPart) ? "1" : ExprIntDim(sPart, context, lines);
                        string readTmp = "_rdLine" + (_tempVarCounter++);
                        lines.Add("string " + readTmp + " = ReadLineFromUnit(" + unitExpr + ", out " + iosExpr + ");");
                        _usesRuntimeHelpers = true;
                        if (string.IsNullOrEmpty(ePart))
                            lines.Add(targetCode + " = SetSubstring(" + targetCode + ", " + sExpr + ", (" + targetCode + " ?? string.Empty).Length, " + readTmp + ");");
                        else
                            lines.Add(targetCode + " = SetSubstring(" + targetCode + ", " + sExpr + ", " + ExprIntDim(ePart, context, lines) + ", " + readTmp + ");");
                        handledSubstr = true;
                    }
                }

                if (!handledSubstr)
                {
                    ExprResult targetRes = ParseExpr(expandedTargets[0], context, null, lines, false);
                    string readCall = "ReadLineFromUnit(" + unitExpr + ", out " + iosExpr + ")";
                    string rhsCode = GetExprParser().CoerceScalarForAssignment(
                        new ExprResult { Code = readCall, ElementType = "string" },
                        targetRes.ElementType);
                    lines.Add(targetRes.Code + " = " + rhsCode + ";");
                }

                AppendReadBranchHandlers(lines, iosExpr, endLabel, errLabel);
                return lines;
            }

            string tokensVar = "_rec" + (_tempVarCounter++);
            lines.Add("string[] " + tokensVar + " = ReadTokensFromUnit(" + unitExpr + ", " + expandedTargets.Count + ", out " + iosExpr + ");");
            lines.Add("if (" + iosExpr + " == 0)");
            lines.Add("{");
            var inner = new List<string>();
            EmitReadTargetAssignments(inner, expandedTargets, tokensVar, context);
            foreach (string l in inner) lines.Add("    " + l);
            lines.Add("}");
            AppendReadBranchHandlers(lines, iosExpr, endLabel, errLabel);
            return lines;
        }

        private List<string> ExpandReadImpliedDoTargets(List<string> rawTargets)
        {
            // Keep simple targets as-is; if any target is an implied-do `(arr(i), i=1,n)`, replace placeholder or handle in EmitReadTargetAssignments
            return rawTargets;
        }

        private void EmitReadTargetAssignments(List<string> dest, List<string> targets, string tokensVar, SymbolContext context)
        {
            string idxExpr = null;
            int staticIdx = 0;
            bool useDynamicIdx = false;

            foreach (string rawT in targets)
            {
                EmitReadTargetItem(dest, rawT, tokensVar, context, ref idxExpr, ref staticIdx, ref useDynamicIdx);
            }
        }

        private void EmitReadTargetItem(
            List<string> dest,
            string rawT,
            string tokensVar,
            SymbolContext context,
            ref string idxExpr,
            ref int staticIdx,
            ref bool useDynamicIdx)
        {
            if (TryParseReadImpliedDo(rawT, context, out string loopVarRaw, out string loopVar, out string startCode, out string endCode, out string stepCode, out List<string> bodyTargets))
            {
                if (!useDynamicIdx)
                {
                    idxExpr = "_tokIdx" + (_tempVarCounter++);
                    dest.Add("int " + idxExpr + " = " + staticIdx + ";");
                    useDynamicIdx = true;
                }
                var loopLocals = new Dictionary<string, VariableInfo>(context.LocalVars, StringComparer.OrdinalIgnoreCase);
                loopLocals[loopVarRaw] = new VariableInfo { RawName = loopVarRaw, Name = loopVar, CSharpType = "int" };
                var loopCtx = new SymbolContext(
                    context.SourceFilePath, context.CurrentNamespace, context.CurrentClass, context.CurrentModule,
                    loopLocals, context.ModuleVars, context.CommonVars, context.Types, context.VisibleSubroutines,
                    context.GenericInterfaces, context.SymbolAliases, context.ImportedCanonicalNames, context.FormatLabels);
                loopCtx.ParentContext = context;
                loopCtx.GenericOperators = context.GenericOperators;
                loopCtx.AbstractInterfaces = context.AbstractInterfaces;
                loopCtx.VisibleVarOwners = context.VisibleVarOwners;
                loopCtx.VisibleSubroutineOwners = context.VisibleSubroutineOwners;
                loopCtx.VisibleTypeOwners = context.VisibleTypeOwners;
                loopCtx.VisibleGenericOwners = context.VisibleGenericOwners;
                loopCtx.FunctionResultFortranName = context.FunctionResultFortranName;
                loopCtx.FunctionResultCSharpName = context.FunctionResultCSharpName;
                loopCtx.FunctionResultElementType = context.FunctionResultElementType;
                loopCtx.FunctionResultVar = context.FunctionResultVar;
                loopCtx.HasImplicitNone = context.HasImplicitNone;

                string cmp = stepCode.Trim().StartsWith("-") ? ">=" : "<=";
                dest.Add("for (" + loopVar + " = " + startCode + "; " + loopVar + " " + cmp + " " + endCode + "; " + loopVar + " += " + stepCode + ")");
                dest.Add("{");
                var innerLines = new List<string>();
                foreach (string bt in bodyTargets)
                {
                    EmitReadTargetItem(innerLines, bt, tokensVar, loopCtx, ref idxExpr, ref staticIdx, ref useDynamicIdx);
                }
                foreach (string il in innerLines) dest.Add("    " + il);
                dest.Add("}");
                return;
            }

            ExprResult tRes = ParseExpr(rawT, context, null, dest, false);
            if (tRes.IsArray)
            {
                if (!useDynamicIdx)
                {
                    idxExpr = "_tokIdx" + (_tempVarCounter++);
                    dest.Add("int " + idxExpr + " = " + staticIdx + ";");
                    useDynamicIdx = true;
                }
                EmitReadArrayElements(dest, tRes.Code, tRes.ElementType, tRes.Rank, tRes.IsDerivedType, tokensVar, context, idxExpr);
                return;
            }

            if (tRes.IsDerivedType)
            {
                DerivedTypeInfo dt = context.ResolveType(tRes.ElementType);
                if (dt != null && dt.Fields.Count > 0)
                {
                    foreach (var f in dt.Fields)
                    {
                        EmitReadTargetItem(dest, rawT + "%" + (f.RawName ?? f.Name), tokensVar, context, ref idxExpr, ref staticIdx, ref useDynamicIdx);
                    }
                    return;
                }
            }
            string targetType = !string.IsNullOrEmpty(tRes.ElementType) ? tRes.ElementType : context.ResolveExpressionElementType(rawT);
            string tokIndex = useDynamicIdx ? (idxExpr + "++") : (staticIdx++).ToString();
            dest.Add(tRes.Code + " = " + BuildTokenParseCall(tokensVar, tokIndex, targetType) + ";");
        }

        private void EmitReadArrayElements(List<string> dest, string arrExpr, string elemType, int rank, bool isDerived, string tokensVar, SymbolContext context, string idxExpr)
        {
            string arrTmp = "_ra" + (_tempVarCounter++);
            dest.Add("var " + arrTmp + " = " + arrExpr + ";");
            int r = Math.Max(1, Math.Min(rank, 4));
            var lvs = new List<string>();
            for (int d = 0; d < r; d++) lvs.Add("_ri" + (_tempVarCounter++));

            // Fortran column-major order: outermost loop is last dimension
            for (int d = r - 1; d >= 0; d--)
            {
                string bound = r == 1 ? (arrTmp + ".Length") : (arrTmp + ".GetLength(" + d + ")");
                dest.Add("for (int " + lvs[d] + " = 0; " + lvs[d] + " < " + bound + "; " + lvs[d] + "++)");
                dest.Add("{");
            }

            string elemRef = arrTmp + "[" + string.Join(", ", lvs) + "]";
            if (isDerived)
            {
                DerivedTypeInfo dt = context.ResolveType(elemType);
                if (dt != null && dt.Fields.Count > 0)
                    EmitReadDerivedIntoCSharpExpr(dest, elemRef, dt, tokensVar, context, idxExpr);
            }
            else
            {
                dest.Add(elemRef + " = " + BuildTokenParseCall(tokensVar, idxExpr + "++", elemType) + ";");
            }

            for (int d = 0; d < r; d++) dest.Add("}");
        }

        private void EmitReadDerivedIntoCSharpExpr(List<string> dest, string csBase, DerivedTypeInfo dt, string tokensVar, SymbolContext context, string idxExpr)
        {
            foreach (var f in dt.Fields)
            {
                string fieldRef = csBase + "." + f.Name;
                if (f.IsArray)
                {
                    EmitReadArrayElements(dest, fieldRef, f.CSharpType, f.Rank, f.IsDerivedType, tokensVar, context, idxExpr);
                }
                else if (f.IsDerivedType)
                {
                    DerivedTypeInfo fdt = context.ResolveType(f.CSharpType);
                    if (fdt != null && fdt.Fields.Count > 0)
                        EmitReadDerivedIntoCSharpExpr(dest, fieldRef, fdt, tokensVar, context, idxExpr);
                }
                else
                {
                    dest.Add(fieldRef + " = " + BuildTokenParseCall(tokensVar, idxExpr + "++", f.CSharpType) + ";");
                }
            }
        }

        private bool TryParseReadImpliedDo(
            string rawItem,
            SymbolContext context,
            out string loopVarRaw,
            out string loopVar,
            out string startCode,
            out string endCode,
            out string stepCode,
            out List<string> bodyTargets)
        {
            loopVarRaw = loopVar = startCode = endCode = stepCode = null;
            bodyTargets = null;
            if (!rawItem.StartsWith("(") || FortranExpressionParser.FindMatchingParen(rawItem, 0) != rawItem.Length - 1)
                return false;
            List<string> parts = FortranExpressionParser.SplitTopLevel(rawItem.Substring(1, rawItem.Length - 2).Trim(), ',');
            if (parts.Count < 3) return false;

            int ctrlIdx = -1, eqIdx = -1;
            for (int c = parts.Count - 2; c >= Math.Max(1, parts.Count - 3); c--)
            {
                int eq = FortranExpressionParser.FindAssignmentEquals(parts[c]);
                if (eq > 0 && Regex.IsMatch(parts[c].Substring(0, eq).Trim(), @"^[A-Za-z_][A-Za-z0-9_$]*$"))
                {
                    ctrlIdx = c; eqIdx = eq; break;
                }
            }
            if (ctrlIdx <= 0) return false;

            loopVarRaw = parts[ctrlIdx].Substring(0, eqIdx).Trim();
            loopVar = context.ResolveCanonicalIdentifier(loopVarRaw);
            startCode = Expr(parts[ctrlIdx].Substring(eqIdx + 1).Trim(), context, "int");
            endCode = Expr(parts[ctrlIdx + 1].Trim(), context, "int");
            stepCode = (ctrlIdx + 2 < parts.Count) ? Expr(parts[ctrlIdx + 2].Trim(), context, "int") : "1";
            bodyTargets = parts.Take(ctrlIdx).Select(p => p.Trim()).ToList();
            return true;
        }

        private void AppendReadBranchHandlers(List<string> lines, string iosExpr, string endLabel, string errLabel)
        {
            if (!string.IsNullOrEmpty(endLabel)) lines.Add("if (" + iosExpr + " < 0) goto L" + endLabel.Trim() + ";");
            if (!string.IsNullOrEmpty(errLabel)) lines.Add("if (" + iosExpr + " > 0) goto L" + errLabel.Trim() + ";");
        }

        private bool IsCharacterLineFormat(string fmtRaw, SymbolContext context)
        {
            string fmt = fmtRaw.Trim();
            if (context.FormatLabels.TryGetValue(fmt, out string labeled)) fmt = labeled;
            return Regex.IsMatch(fmt, @"^['""]?\(\s*A\d*\s*\)['""]?$", RegexOptions.IgnoreCase);
        }

        private string ResolveFormatExpression(string fmtRaw, SymbolContext context)
        {
            string trimmed = fmtRaw.Trim();
            if (context.FormatLabels.TryGetValue(trimmed, out string labeled))
                return "\"" + labeled.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            if (int.TryParse(trimmed, out _))
                return "\"*\"";
            ExprResult res = ParseExpr(trimmed, context, "string");
            return GetExprParser().CoerceScalarForAssignment(res, "string");
        }

        private static string BuildTokenParseCall(string tokensVar, string indexExpr, string csharpType)
        {
            switch (csharpType)
            {
                case "int": return "ParseInt(" + tokensVar + ", " + indexExpr + ")";
                case "float": return "ParseFloat(" + tokensVar + ", " + indexExpr + ")";
                case "double": return "ParseDouble(" + tokensVar + ", " + indexExpr + ")";
                case "bool": return "ParseBool(" + tokensVar + ", " + indexExpr + ")";
                default: return "ParseString(" + tokensVar + ", " + indexExpr + ")";
            }
        }

        private List<string> BuildConsoleReadStatements(string payload, SymbolContext context)
        {
            var vars = FortranExpressionParser.SplitTopLevel(payload, ',').Select(v => v.Trim()).Where(v => !string.IsNullOrEmpty(v)).ToList();
            if (vars.Count == 0) return new List<string> { "Console.ReadLine();" };
            var stmts = new List<string>();
            foreach (string v in vars)
            {
                string tCode = Expr(v, context);
                string tType = context.ResolveExpressionElementType(v);
                switch (tType)
                {
                    case "int": stmts.Add(tCode + " = int.Parse(Console.ReadLine());"); break;
                    case "float": stmts.Add(tCode + " = float.Parse(Console.ReadLine());"); break;
                    case "double": stmts.Add(tCode + " = double.Parse(Console.ReadLine());"); break;
                    case "bool": stmts.Add(tCode + " = bool.Parse(Console.ReadLine());"); break;
                    default: stmts.Add(tCode + " = Console.ReadLine();"); break;
                }
            }
            return stmts;
        }

        private static bool TryParseCallStatement(string line, out string rawTarget, out string rawArgsText)
        {
            rawTarget = null;
            rawArgsText = string.Empty;
            if (string.IsNullOrWhiteSpace(line)) return false;
            string s = line.Trim();
            Match m = CallRegex.Match(s);
            if (m.Success)
            {
                rawTarget = m.Groups[1].Value;
                rawArgsText = m.Groups[2].Success ? m.Groups[2].Value : string.Empty;
                return true;
            }
            Match head = Regex.Match(s, @"^CALL\s+([A-Za-z_][A-Za-z0-9_$]*)", RegexOptions.IgnoreCase);
            if (!head.Success) return false;
            int startTarget = head.Groups[1].Index;
            int p = head.Length;
            while (p < s.Length)
            {
                while (p < s.Length && char.IsWhiteSpace(s[p])) p++;
                if (p >= s.Length) break;
                if (s[p] == '%')
                {
                    p++;
                    while (p < s.Length && char.IsWhiteSpace(s[p])) p++;
                    int idStart = p;
                    while (p < s.Length && (char.IsLetterOrDigit(s[p]) || s[p] == '_' || s[p] == '$')) p++;
                    if (p == idStart) return false;
                    continue;
                }
                if (s[p] == '(')
                {
                    int close = FortranExpressionParser.FindMatchingParen(s, p);
                    if (close < 0) return false;
                    int after = close + 1;
                    while (after < s.Length && char.IsWhiteSpace(s[after])) after++;
                    if (after < s.Length && s[after] == '%')
                    {
                        p = after;
                        continue;
                    }
                    if (after == s.Length)
                    {
                        rawTarget = s.Substring(startTarget, p - startTarget).Trim();
                        rawArgsText = s.Substring(p + 1, close - p - 1);
                        return rawTarget.Length > 0;
                    }
                    return false;
                }
                return false;
            }
            rawTarget = s.Substring(startTarget).Trim();
            return rawTarget.Length > 0;
        }

        private List<string> BuildCallStatements(string rawSubName, string rawArgsText, SymbolContext context)
        {
            var rawArgs = ParseRawSubArgs(rawArgsText);
            var preambleLines = new List<string>();

            // Type-bound procedure call: call obj%method(args)
            int lastPctIdx = rawSubName.LastIndexOf('%');
            if (lastPctIdx > 0)
            {
                string recvRaw = rawSubName.Substring(0, lastPctIdx).Trim();
                string mRaw = rawSubName.Substring(lastPctIdx + 1).Trim();
                ExprResult recvRes = ParseExpr(recvRaw, context, null, preambleLines, true);
                DerivedTypeInfo recvDt = recvRes.IsDerivedType ? context.ResolveType(recvRes.ElementType) : null;
                VariableInfo fieldProc = recvDt != null ? context.ResolveFieldInfo(recvDt, mRaw) : null;
                if (fieldProc != null && fieldProc.IsProcedurePointer)
                {
                    SubroutineSignature ifaceSig = context.ResolveAbstractInterface(fieldProc.ProcedureInterfaceName);
                    var pArgs = new List<string>();
                    if (ifaceSig != null)
                    {
                        for (int k = 0; k < rawArgs.Count && k < ifaceSig.Parameters.Count; k++)
                        {
                            SubroutineParameter mp = ifaceSig.Parameters[k];
                            ExprResult ar = ParseExpr(rawArgs[k].ValueText, context, mp.ElementType, preambleLines, true);
                            pArgs.Add(!string.IsNullOrEmpty(mp.Modifier) && ar.IsLValue ? (mp.Modifier + " " + ar.Code) : GetExprParser().CoerceScalarForAssignment(ar, mp.CSharpType));
                        }
                    }
                    else
                    {
                        foreach (var ra in rawArgs) pArgs.Add(ParseExpr(ra.ValueText, context, null, preambleLines, true).Code);
                    }
                    preambleLines.Add(recvRes.Code + "." + fieldProc.Name + "(" + string.Join(", ", pArgs) + ");");
                    return preambleLines;
                }

                string targetProc = (recvDt != null && recvDt.TypeBoundProcedures != null && recvDt.TypeBoundProcedures.TryGetValue(mRaw, out string bt)) ? bt : mRaw;
                SubroutineSignature mSig = context.ResolveSubroutine(targetProc) ?? ResolveGlobalOrImportedSubroutine(targetProc, context, rawArgs.Count + 1, false);
                var mCallArgs = new List<string>();
                if (mSig != null && mSig.Parameters.Count > 1)
                {
                    for (int k = 0; k < rawArgs.Count && (k + 1) < mSig.Parameters.Count; k++)
                    {
                        SubroutineParameter mp = mSig.Parameters[k + 1];
                        ExprResult ar = ParseExpr(rawArgs[k].ValueText, context, mp.ElementType, preambleLines, true);
                        mCallArgs.Add(!string.IsNullOrEmpty(mp.Modifier) && ar.IsLValue ? (mp.Modifier + " " + ar.Code) : GetExprParser().CoerceScalarForAssignment(ar, mp.CSharpType));
                    }
                }
                else
                {
                    foreach (var ra in rawArgs) mCallArgs.Add(ParseExpr(ra.ValueText, context, null, preambleLines, true).Code);
                }
                preambleLines.Add(recvRes.Code + "." + FortranIdentifierHelper.SanitizeIdentifier(mRaw) + "(" + string.Join(", ", mCallArgs) + ");");
                return preambleLines;
            }

            if (_intrinsicSubroutines.TryGetValue(rawSubName, out IntrinsicCallHandler intrinsicHandler))
            {
                List<string> handled = intrinsicHandler(rawArgs, context, preambleLines);
                if (handled != null)
                {
                    preambleLines.AddRange(handled);
                    return preambleLines;
                }
            }

            var altLabels = new List<string>();
            var filteredRawArgs = new List<RawSubArg>();
            foreach (var a in rawArgs)
            {
                if (a.ValueText.StartsWith("*") && a.ValueText.Length > 1)
                {
                    altLabels.Add(a.ValueText.Substring(1).Trim());
                }
                else
                {
                    filteredRawArgs.Add(a);
                }
            }
            rawArgs = filteredRawArgs;

            if (altLabels.Count > 0)
            {
                _usesRuntimeHelpers = true;
                preambleLines.Add("LastAltReturn = 0;");
            }

            VariableInfo procVar = context.ResolveVar(rawSubName);
            SubroutineSignature sig = null;
            ModuleDefinition sOwnerMod = null;
            if (procVar != null && procVar.IsProcedurePointer)
            {
                SubroutineSignature ifaceSig = context.ResolveAbstractInterface(procVar.ProcedureInterfaceName);
                if (ifaceSig != null)
                {
                    sig = new SubroutineSignature
                    {
                        RawName = procVar.RawName,
                        Name = procVar.Name,
                        IsFunction = false,
                        Parameters = ifaceSig.Parameters
                    };
                }
                else
                {
                    var delArgs = rawArgs.Select(a => ParseExpr(a.ValueText, context, null, preambleLines, true).Code).ToList();
                    preambleLines.Add(procVar.Name + "(" + string.Join(", ", delArgs) + ");");
                    for (int k = 0; k < altLabels.Count; k++)
                        preambleLines.Add("if (LastAltReturn == " + (k + 1) + ") goto L" + altLabels[k] + ";");
                    return preambleLines;
                }
            }

            if (sig == null)
            {
                sig = context.ResolveSubroutine(rawSubName, out sOwnerMod);
            }

            if (sig == null)
            {
                List<string> genProcs = context.ResolveGenericInterface(rawSubName, out ModuleDefinition genOwner);
                if (genProcs != null && genProcs.Count > 0)
                {
                    var probeArgs = rawArgs.Select(a => ParseExpr(a.ValueText, context, null, null, false)).ToList();
                    var probeKws = rawArgs.Select(a => a.KeywordName).ToList();
                    sig = PickBestGenericOverload(genProcs, probeArgs, probeKws, context, genOwner);
                    if (sig != null)
                    {
                        context.ResolveSubroutine(sig.RawName ?? sig.Name, out sOwnerMod);
                        if (sOwnerMod == null) sOwnerMod = genOwner;
                    }
                }
            }
            if (sig == null)
            {
                sig = ResolveGlobalOrImportedSubroutine(rawSubName, context, rawArgs.Count, false);
            }

            if (sig == null)
            {
                string canonicalCallName = (procVar != null && procVar.IsExternal) ? procVar.Name : context.ResolveCanonicalIdentifier(rawSubName);
                var argResults = rawArgs.Select(a => ParseExpr(a.ValueText, context, null, preambleLines, true)).ToList();
                var convArgs = argResults.Select(r => r.Code).ToList();

                bool isExternalDllProc = context.CrayPointerProcs.Contains(rawSubName) || (procVar != null && procVar.IsExternal);
                bool canEmitStub = isExternalDllProc || Regex.IsMatch(rawSubName, @"^[A-Za-z_][A-Za-z0-9_$]*$");
                if (canEmitStub)
                {
                    string stubName = FortranIdentifierHelper.SanitizeIdentifier(rawSubName);
                    canonicalCallName = stubName;
                    var existingStub = context.UnresolvedInterfaceProcs.FirstOrDefault(x =>
                        string.Equals(x.Name, stubName, StringComparison.OrdinalIgnoreCase) &&
                        x.Parameters.Count == argResults.Count);
                    if (existingStub != null)
                    {
                        for (int k = 0; k < argResults.Count; k++)
                        {
                            ExprResult ar = argResults[k];
                            string elemType = string.IsNullOrEmpty(ar.ElementType) ? "double" : ar.ElementType;
                            string csType = QualifyTypeForEmit(context, elemType, ar.IsArray, ar.Rank);
                            if (!string.Equals(existingStub.Parameters[k].CSharpType, csType, StringComparison.OrdinalIgnoreCase))
                            {
                                existingStub.Parameters[k].ElementType = "object";
                                existingStub.Parameters[k].CSharpType = "object";
                                existingStub.Parameters[k].IsArray = false;
                                existingStub.Parameters[k].Rank = 0;
                            }
                        }
                    }
                    else
                    {
                        var synSig = new SubroutineSignature
                        {
                            RawName = rawSubName,
                            Name = stubName,
                            IsFunction = false
                        };
                        for (int k = 0; k < argResults.Count; k++)
                        {
                            ExprResult ar = argResults[k];
                            string elemType = string.IsNullOrEmpty(ar.ElementType) ? "double" : ar.ElementType;
                            string csType = QualifyTypeForEmit(context, elemType, ar.IsArray, ar.Rank);
                            synSig.Parameters.Add(new SubroutineParameter
                            {
                                RawName = "_p" + k,
                                Name = "_p" + k,
                                ElementType = elemType,
                                CSharpType = csType,
                                Modifier = string.Empty,
                                IsArray = ar.IsArray,
                                Rank = ar.Rank
                            });
                        }
                        context.UnresolvedInterfaceProcs.Add(synSig);
                    }
                }

                string note = isExternalDllProc ? string.Empty : " // External subroutine signature not found";
                preambleLines.Add(canonicalCallName + "(" + string.Join(", ", convArgs) + ");" + note);
                for (int k = 0; k < altLabels.Count; k++)
                    preambleLines.Add("if (LastAltReturn == " + (k + 1) + ") goto L" + altLabels[k] + ";");
                return preambleLines;
            }

            var bound = new RawSubArg[sig.Parameters.Count];
            int posIdx = 0;
            foreach (RawSubArg ra in rawArgs)
            {
                if (!string.IsNullOrEmpty(ra.KeywordName))
                {
                    int idx = sig.Parameters.FindIndex(p => string.Equals(p.RawName ?? p.Name, ra.KeywordName, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0) bound[idx] = ra;
                }
                else
                {
                    while (posIdx < bound.Length && bound[posIdx] != null) posIdx++;
                    if (posIdx < bound.Length) bound[posIdx++] = ra;
                }
            }

            var formattedArgs = new List<string>();
            var postCallLines = new List<string>();
            for (int i = 0; i < sig.Parameters.Count; i++)
            {
                SubroutineParameter param = sig.Parameters[i];
                RawSubArg ra = i < bound.Length ? bound[i] : null;
                if (ra == null)
                {
                    // Omitted optional arg
                    string tmp = "_arg" + (_tempVarCounter++);
                    string qParamType = QualifyTypeForEmit(context, param.ElementType ?? param.CSharpType, param.IsArray, param.Rank);
                    string defVal = param.IsArray ? "null" : ("default(" + qParamType + ")");
                    if (param.Modifier == "ref" || param.Modifier == "out")
                    {
                        preambleLines.Add(qParamType + " " + tmp + " = " + defVal + ";");
                        formattedArgs.Add((param.Modifier == "out" ? "out " : "ref ") + tmp);
                    }
                    else
                    {
                        formattedArgs.Add(defVal);
                    }
                    continue;
                }

                ExprResult argRes;
                if (param.IsExternalProc && Regex.IsMatch(ra.ValueText.Trim(), @"^[A-Za-z_][A-Za-z0-9_$]*$"))
                {
                    string procId = ra.ValueText.Trim();
                    SubroutineSignature procArgSig = context.ResolveSubroutine(procId, out ModuleDefinition procArgOwner)
                        ?? ResolveGlobalOrImportedSubroutine(procId, context, -1, null);
                    if (procArgSig != null)
                    {
                        string qProc;
                        if (procArgOwner != null) qProc = QualifyModuleMember(context, procArgOwner, procArgSig.Name);
                        else if (!string.IsNullOrEmpty(procArgSig.OwnerModule)) qProc = QualifyModuleMember(context, ResolveModuleDefinition(procArgSig.OwnerModule, context.SourceFilePath, null), procArgSig.Name);
                        else if (!string.IsNullOrEmpty(procArgSig.OwnerClass) && (!string.Equals(procArgSig.OwnerClass, context.CurrentClass, StringComparison.OrdinalIgnoreCase) ||
                            !string.Equals(procArgSig.OwnerNamespace ?? "ConvertedFortran", context.CurrentNamespace ?? "ConvertedFortran", StringComparison.OrdinalIgnoreCase)))
                        {
                            bool needNs = !string.Equals(procArgSig.OwnerNamespace ?? "ConvertedFortran", context.CurrentNamespace ?? "ConvertedFortran", StringComparison.OrdinalIgnoreCase) ||
                                          context.ResolveVar(procArgSig.OwnerClass) != null ||
                                          context.LocalVars.ContainsKey(procArgSig.OwnerClass) ||
                                          context.ResolveType(procArgSig.OwnerClass) != null;
                            string qCls = needNs ? ((!string.IsNullOrEmpty(procArgSig.OwnerNamespace) ? procArgSig.OwnerNamespace : "ConvertedFortran") + "." + procArgSig.OwnerClass) : procArgSig.OwnerClass;
                            qProc = qCls + "." + procArgSig.Name;
                        }

                        else qProc = procArgSig.Name;
                        if (param.CSharpType != null && (param.CSharpType.StartsWith("Action<") ||
                            param.CSharpType.StartsWith("Func<")) && procArgSig.Parameters.Any(p => !string.IsNullOrEmpty(p.Modifier)))
                        {
                            var lamParams = new List<string>();
                            var lamBody = new List<string>();
                            var lamCall = new List<string>();
                            for (int lp = 0; lp < procArgSig.Parameters.Count; lp++)
                            {
                                var sp = procArgSig.Parameters[lp];
                                string pn = "_lp" + lp;
                                lamParams.Add(pn);
                                if (sp.Modifier == "ref" || sp.Modifier == "out")
                                {
                                    string ln = "_lv" + lp;
                                    lamBody.Add("var " + ln + " = " + pn + ";");
                                    lamCall.Add(sp.Modifier + " " + ln);
                                }
                                else lamCall.Add(pn);
                            }
                            string callStmt = (procArgSig.IsFunction ? "return " : "") + qProc + "(" + string.Join(", ", lamCall) + ");";
                            formattedArgs.Add("(" + string.Join(", ", lamParams) + ") => { " + string.Join(" ", lamBody) + " " + callStmt + " }");
                            continue;
                        }
                        formattedArgs.Add(qProc);
                        continue;
                    }
                }
                argRes = ParseExpr(ra.ValueText, context, param.ElementType, preambleLines, true);

                // 1. Cross-module derived-type marshalling (must run BEFORE 1D/2D array checks)
                if (argRes.IsDerivedType && !string.IsNullOrEmpty(param.ElementType))
                {
                    DerivedTypeInfo srcDt = context.ResolveType(argRes.ElementType, out ModuleDefinition srcMod);
                    if (srcDt == null) srcDt = ResolveDerivedTypeGlobal(argRes.ElementType, null, context.SourceFilePath);
                    ModuleDefinition sigOwnerMod = !string.IsNullOrEmpty(sig.OwnerModule) ? FindScannedModule(sig.SourceFilePath, sig.OwnerModule) : null;
                    DerivedTypeInfo dstDt = ResolveDerivedTypeForSig(param.ElementType, sig, sigOwnerMod, out ModuleDefinition dstMod);
                    if (dstMod == null && !string.IsNullOrEmpty(param.TypeOwnerModule))
                        dstMod = ResolveModuleDefinition(param.TypeOwnerModule, sig.SourceFilePath, new[] { param.ElementType });

                    string srcFull = (srcMod != null ? (srcMod.NamespaceName + "." + srcMod.CSharpClassName + ".") : "") + (srcDt != null ? srcDt.Name : argRes.ElementType);
                    string dstFull = (dstMod != null ? (dstMod.NamespaceName + "." + dstMod.CSharpClassName + ".") : "") + (dstDt != null ? dstDt.Name : param.ElementType);

                    if (srcDt != null && dstDt != null && !string.Equals(srcFull, dstFull, StringComparison.OrdinalIgnoreCase))
                    {
                        string qualElem = dstFull;
                        string mTmp = "_m" + (_tempVarCounter++);
                        Func<VariableInfo, VariableInfo, bool> compatField = (sf, df) =>
                            sf != null && sf.IsArray == df.IsArray && sf.Rank == df.Rank && !sf.IsDerivedType && !df.IsDerivedType && sf.CSharpType == df.CSharpType;

                        if (!param.IsArray && !argRes.IsArray)
                        {
                            preambleLines.Add(qualElem + " " + mTmp + " = " + qualElem + ".CreateDefault();");
                            foreach (var df in dstDt.Fields)
                            {
                                var sf = srcDt.Fields.FirstOrDefault(x => string.Equals(x.Name, df.Name, StringComparison.OrdinalIgnoreCase));
                                if (compatField(sf, df)) preambleLines.Add(mTmp + "." + df.Name + " = " + argRes.Code + "." + sf.Name + ";");
                            }
                            formattedArgs.Add((string.IsNullOrEmpty(param.Modifier) ? "" : (param.Modifier + " ")) + mTmp);
                            if ((param.Modifier == "ref" || param.Modifier == "out") && argRes.IsLValue)
                            {
                                foreach (var df in dstDt.Fields)
                                {
                                    var sf = srcDt.Fields.FirstOrDefault(x => string.Equals(x.Name, df.Name, StringComparison.OrdinalIgnoreCase));
                                    if (compatField(sf, df)) postCallLines.Add(argRes.Code + "." + sf.Name + " = " + mTmp + "." + df.Name + ";");
                                }
                            }
                            continue;
                        }
                        if (param.IsArray && param.Rank == 1 && argRes.IsArray && argRes.Rank == 1)
                        {
                            string iv = "_mi" + (_tempVarCounter++);
                            var copyIn = dstDt.Fields
                                .Select(df => new { df, sf = srcDt.Fields.FirstOrDefault(x => string.Equals(x.Name, df.Name, StringComparison.OrdinalIgnoreCase)) })
                                .Where(p => compatField(p.sf, p.df))
                                .ToList();
                            preambleLines.Add(qualElem + "[] " + mTmp + " = " + argRes.Code + " == null ? null : new " + qualElem + "[" + argRes.Code + ".Length];");
                            preambleLines.Add("if (" + mTmp + " != null) for (int " + iv + " = 0; " + iv + " < " + mTmp + ".Length; " + iv + "++) { " + mTmp + "[" + iv + "] = " + qualElem + ".CreateDefault(); " +
                                string.Join(" ", copyIn.Select(p => mTmp + "[" + iv + "]." + p.df.Name + " = " + argRes.Code + "[" + iv + "]." + p.sf.Name + ";")) + " }");
                            formattedArgs.Add((string.IsNullOrEmpty(param.Modifier) ? "" : (param.Modifier + " ")) + mTmp);
                            if (!string.Equals(param.Intent, "IN", StringComparison.OrdinalIgnoreCase) && copyIn.Count > 0)
                            {
                                string ov = "_mo" + (_tempVarCounter++);
                                postCallLines.Add("if (" + mTmp + " != null && " + argRes.Code + " != null) for (int " + ov + " = 0; " + ov + " < Math.Min(" + mTmp + ".Length, " + argRes.Code + ".Length); " + ov + "++) { " +
                                    string.Join(" ", copyIn.Select(p => argRes.Code + "[" + ov + "]." + p.sf.Name + " = " + mTmp + "[" + ov + "]." + p.df.Name + ";")) + " }");
                            }
                            continue;
                        }
                    }
                }

                // 2. 1D array sequence association
                if (param.IsArray && param.Rank <= 1 && !string.IsNullOrEmpty(param.ElementType))
                {
                    if (argRes.IsArray && argRes.Rank == 1 && string.Equals(argRes.ElementType, param.ElementType, StringComparison.OrdinalIgnoreCase))
                    {
                        formattedArgs.Add((string.IsNullOrEmpty(param.Modifier) ? "" : (param.Modifier + " ")) + argRes.Code);
                        continue;
                    }
                    _usesRuntimeHelpers = true;
                    string qualElem = QualifyTypeForEmit(context, param.ElementType);
                    string seqTmp = "_seq" + (_tempVarCounter++);
                    if (!argRes.IsArray && string.Equals(argRes.ElementType, "object", StringComparison.Ordinal))
                    {
                        preambleLines.Add(qualElem + "[] " + seqTmp + " = (" + argRes.Code + " as " + qualElem + "[]) ?? (" + argRes.Code + " is Array ? SeqTo1D<" + qualElem + ">((Array)" + argRes.Code + ") : null);");
                    }
                    else if (argRes.IsArray)
                    {
                        preambleLines.Add(qualElem + "[] " + seqTmp + " = SeqTo1D<" + qualElem + ">(" + argRes.Code + ");");
                        if (argRes.IsLValue && !string.Equals(param.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                            postCallLines.Add("SeqFrom1D(" + argRes.Code + ", " + seqTmp + ");");
                    }
                    else if (argRes.IsArrayElement && argRes.ArrayElementIndices.Count == 1)
                    {
                        string idxTmp = "_idx" + (_tempVarCounter++);
                        preambleLines.Add("int " + idxTmp + " = " + argRes.ArrayElementIndices[0] + ";");
                        preambleLines.Add(qualElem + "[] " + seqTmp + " = SeqSliceFrom<" + qualElem + ">(" + argRes.ArrayBaseCode + ", " + idxTmp + ");");
                        if (!argRes.IsReadOnlyLValue && !string.Equals(param.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                            postCallLines.Add("SeqSliceBack(" + argRes.ArrayBaseCode + ", " + idxTmp + ", " + seqTmp + ");");
                    }
                    else if (argRes.IsArrayElement && argRes.ArrayElementIndices.Count == 2)
                    {
                        string idxTmp = "_idx" + (_tempVarCounter++);
                        preambleLines.Add("int " + idxTmp + " = (" + argRes.ArrayElementIndices[1] + ") * " + argRes.ArrayBaseCode + ".GetLength(0) + (" + argRes.ArrayElementIndices[0] + ");");
                        preambleLines.Add(qualElem + "[] " + seqTmp + " = SeqSliceFrom<" + qualElem + ">(" + argRes.ArrayBaseCode + ", " + idxTmp + ");");
                        if (!argRes.IsReadOnlyLValue && !string.Equals(param.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                            postCallLines.Add("SeqSliceBack(" + argRes.ArrayBaseCode + ", " + idxTmp + ", " + seqTmp + ");");
                    }
                    else if (argRes.IsArrayElement && argRes.ArrayElementIndices.Count == 3)
                    {
                        string idxTmp = "_idx" + (_tempVarCounter++);
                        preambleLines.Add("int " + idxTmp + " = (((" + argRes.ArrayElementIndices[2] + ") * " + argRes.ArrayBaseCode + ".GetLength(1) + (" + argRes.ArrayElementIndices[1] + ")) * " + argRes.ArrayBaseCode + ".GetLength(0) + (" + argRes.ArrayElementIndices[0] + "));");
                        preambleLines.Add(qualElem + "[] " + seqTmp + " = SeqSliceFrom<" + qualElem + ">(" + argRes.ArrayBaseCode + ", " + idxTmp + ");");
                        if (!argRes.IsReadOnlyLValue && !string.Equals(param.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                            postCallLines.Add("SeqSliceBack(" + argRes.ArrayBaseCode + ", " + idxTmp + ", " + seqTmp + ");");
                    }
                    else
                    {
                        string elemInit = GetExprParser().CoerceScalarForAssignment(argRes, param.ElementType);
                        preambleLines.Add(qualElem + "[] " + seqTmp + " = new " + qualElem + "[] { " + elemInit + " };");
                        if (argRes.IsLValue && !argRes.IsReadOnlyLValue && !string.Equals(param.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                        {
                            string backExpr = argRes.ElementType == param.ElementType
                                ? (seqTmp + "[0]")
                                : GetExprParser().CoerceScalarForAssignment(new ExprResult { Code = seqTmp + "[0]", ElementType = param.ElementType }, argRes.ElementType);
                            postCallLines.Add(argRes.Code + " = " + backExpr + ";");
                        }
                    }
                    formattedArgs.Add((string.IsNullOrEmpty(param.Modifier) ? "" : (param.Modifier + " ")) + seqTmp);
                    continue;
                }

                // 3. 2D-4D array sequence association
                if (param.IsArray && param.Rank >= 2 && param.Rank <= 4 && !string.IsNullOrEmpty(param.ElementType) &&
                    !(argRes.IsArray && argRes.Rank == param.Rank &&
                    string.Equals(argRes.ElementType, param.ElementType, StringComparison.OrdinalIgnoreCase)))
                {
                    _usesRuntimeHelpers = true;
                    string qualElem = QualifyTypeForEmit(context, param.ElementType);
                    string seqTmp = "_seq" + (_tempVarCounter++);
                    string rankBrackets = "[" + new string(',', param.Rank - 1) + "]";
                    if (argRes.IsArray)
                    {
                        string fn = param.Rank == 2 ? "SeqTo2D" : (param.Rank == 3 ? "SeqTo3D" : "SeqTo4D");
                        preambleLines.Add(qualElem + rankBrackets + " " + seqTmp + " = " + fn + "<" + qualElem + ">(" + argRes.Code + ");");
                        if (param.Rank == 2 && argRes.IsLValue && !string.Equals(param.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                            postCallLines.Add("SeqFrom2D(" + argRes.Code + ", " + seqTmp + ");");
                    }
                    else
                    {
                        string elemInit = GetExprParser().CoerceScalarForAssignment(argRes, param.ElementType);
                        string initBrace = param.Rank == 2 ? ("{ { " + elemInit + " } }")
                            : (param.Rank == 3 ? ("{ { { " + elemInit + " } } }") : ("{ { { { " + elemInit + " } } } }"));
                        preambleLines.Add(qualElem + rankBrackets + " " + seqTmp + " = new " + qualElem + "[" + string.Join(", ", Enumerable.Repeat("1", param.Rank)) + "] " + initBrace + ";");
                    }
                    formattedArgs.Add((string.IsNullOrEmpty(param.Modifier) ? "" : (param.Modifier + " ")) + seqTmp);
                    continue;
                }

                if (string.IsNullOrEmpty(param.Modifier))
                {
                    formattedArgs.Add(GetExprParser().CoerceScalarForAssignment(argRes, param.CSharpType));
                }
                else if (argRes.IsLValue && !argRes.IsReadOnlyLValue && (argRes.ElementType == param.ElementType || argRes.IsArray))
                {
                    formattedArgs.Add(param.Modifier + " " + argRes.Code);
                }
                else
                {
                    string tempName = "_arg" + (_tempVarCounter++);
                    string qualParamType = QualifyTypeForEmit(context, param.ElementType ?? param.CSharpType, param.IsArray, param.Rank);
                    if (param.Modifier == "out")
                    {
                        preambleLines.Add(qualParamType + " " + tempName + ";");
                        formattedArgs.Add("out " + tempName);
                    }
                    else
                    {
                        string initExpr = GetExprParser().CoerceScalarForAssignment(argRes, param.CSharpType);
                        preambleLines.Add(qualParamType + " " + tempName + " = " + initExpr + ";");
                        formattedArgs.Add("ref " + tempName);
                    }
                    if (argRes.IsLValue && !argRes.IsReadOnlyLValue && !string.IsNullOrEmpty(argRes.ElementType) && !param.IsArray)
                    {
                        string backExpr = GetExprParser().CoerceScalarForAssignment(new ExprResult { Code = tempName, ElementType = param.ElementType }, argRes.ElementType);
                        postCallLines.Add(argRes.Code + " = " + backExpr + ";");
                    }
                }
            }

            for (int i = 0; i < sig.Parameters.Count; i++)
            {
                if (sig.Parameters[i].IsOptional)
                {
                    bool present = i < bound.Length && bound[i] != null;
                    formattedArgs.Add(present ? "true" : "false");
                }
            }

            string callTarget = sig.Name;
            if (!string.IsNullOrEmpty(sig.OwnerModule))
            {
                ModuleDefinition callMod = sOwnerMod ?? ResolveModuleDefinition(sig.OwnerModule, context.SourceFilePath, null);
                callTarget = callMod != null ? QualifyModuleMember(context, callMod, sig.Name) : sig.Name;
            }
            if (!string.IsNullOrEmpty(sig.OwnerClass) && string.IsNullOrEmpty(sig.OwnerModule) && 
                (!string.Equals(sig.OwnerClass, context.CurrentClass, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(sig.OwnerNamespace ?? "ConvertedFortran", context.CurrentNamespace ?? "ConvertedFortran", StringComparison.OrdinalIgnoreCase)))
            {
                bool needNs = !string.Equals(sig.OwnerNamespace ?? "ConvertedFortran", context.CurrentNamespace ?? "ConvertedFortran", StringComparison.OrdinalIgnoreCase) ||
                              context.ResolveVar(sig.OwnerClass) != null ||
                              context.LocalVars.ContainsKey(sig.OwnerClass) ||
                              context.ResolveType(sig.OwnerClass) != null;
                string qual = needNs
                    ? ((!string.IsNullOrEmpty(sig.OwnerNamespace) ? sig.OwnerNamespace : "ConvertedFortran") + "." + sig.OwnerClass)
                    : sig.OwnerClass;
                callTarget = qual + "." + sig.Name;
            }

            preambleLines.Add(callTarget + "(" + string.Join(", ", formattedArgs) + ");");
            preambleLines.AddRange(postCallLines);
            for (int k = 0; k < altLabels.Count; k++)
            {
                preambleLines.Add("if (LastAltReturn == " + (k + 1) + ") goto L" + altLabels[k] + ";");
            }
            return preambleLines;
        }

        private static List<RawSubArg> ParseRawSubArgs(string rawArgsText)
        {
            var list = new List<RawSubArg>();
            foreach (string raw in FortranExpressionParser.SplitTopLevel(rawArgsText, ','))
            {
                string t = raw.Trim();
                if (string.IsNullOrEmpty(t)) continue;
                int eq = FortranExpressionParser.FindAssignmentEquals(t);
                if (eq > 0 && Regex.IsMatch(t.Substring(0, eq).Trim(), @"^[A-Za-z_][A-Za-z0-9_$]*$"))
                {
                    list.Add(new RawSubArg
                    {
                        RawText = t,
                        KeywordName = t.Substring(0, eq).Trim(),
                        ValueText = t.Substring(eq + 1).Trim()
                    });
                }
                else
                {
                    list.Add(new RawSubArg { RawText = t, ValueText = t });
                }
            }
            return list;
        }

        private static bool TryParseSubroutineHeader(string line, out string name, out List<string> paramNames)
        {
            name = null;
            paramNames = new List<string>();
            string s = Regex.Replace(line.Trim(), @"^(?:(?:PURE|ELEMENTAL|IMPURE|RECURSIVE|MODULE)\s+)+", "", RegexOptions.IgnoreCase);
            Match m = Regex.Match(s, @"^SUBROUTINE\s+([A-Za-z_][A-Za-z0-9_$]*)\s*(?:\(([^)]*)\))?(?:\s+BIND\s*\([^)]*\))?$", RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            name = m.Groups[1].Value;
            if (m.Groups[2].Success)
                paramNames = FortranExpressionParser.SplitTopLevel(m.Groups[2].Value, ',').Select(p => p.Trim()).Where(p => !string.IsNullOrEmpty(p)).ToList();
            return true;
        }

        private static bool TryParseFunctionHeader(
            string line,
            out string baseType,
            out string kindSpec,
            out string name,
            out List<string> paramNames,
            out string resultVar)
        {
            baseType = null;
            kindSpec = null;
            name = null;
            paramNames = new List<string>();
            resultVar = null;

            string s = Regex.Replace(line.Trim(), @"^(?:(?:PURE|ELEMENTAL|IMPURE|RECURSIVE|MODULE)\s+)+", "", RegexOptions.IgnoreCase);

            // Optional leading return type with balanced () or *spec
            Match typeM = Regex.Match(s, @"^(INTEGER|REAL|DOUBLE\s*PRECISION|DOUBLE\s*COMPLEX|LOGICAL|CHARACTER|COMPLEX|TYPE|CLASS)\b", RegexOptions.IgnoreCase);
            if (typeM.Success)
            {
                baseType = typeM.Groups[1].Value;
                int pos = typeM.Length;
                while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
                if (pos < s.Length && s[pos] == '(')
                {
                    int close = FortranExpressionParser.FindMatchingParen(s, pos);
                    if (close > pos)
                    {
                        kindSpec = s.Substring(pos + 1, close - pos - 1).Trim();
                        pos = close + 1;
                        if (string.Equals(baseType, "TYPE", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(baseType, "CLASS", StringComparison.OrdinalIgnoreCase))
                        {
                            baseType = baseType + "(" + kindSpec + ")";
                            kindSpec = null;
                        }
                    }
                }
                else if (pos < s.Length && s[pos] == '*')
                {
                    kindSpec = ParseAsteriskKindSpec(s, ref pos);
                }
                s = Regex.Replace(s.Substring(pos).Trim(), @"^(?:(?:PURE|ELEMENTAL|IMPURE|RECURSIVE|MODULE)\s+)+", "", RegexOptions.IgnoreCase);
            }

            Match fnM = Regex.Match(s, @"^FUNCTION\s+([A-Za-z_][A-Za-z0-9_$]*)\s*(?:\(([^)]*)\))?(.*)$", RegexOptions.IgnoreCase);
            if (!fnM.Success) return false;
            name = fnM.Groups[1].Value;
            if (fnM.Groups[2].Success)
                paramNames = FortranExpressionParser.SplitTopLevel(fnM.Groups[2].Value, ',').Select(p => p.Trim()).Where(p => !string.IsNullOrEmpty(p)).ToList();

            string tail = fnM.Groups[3].Value.Trim();
            Match resM = Regex.Match(tail, @"\bRESULT\s*\(\s*([A-Za-z_][A-Za-z0-9_$]*)\s*\)", RegexOptions.IgnoreCase);
            resultVar = resM.Success ? resM.Groups[1].Value : name;
            return true;
        }

        private static bool TryParseTypeStart(string line, out string typeName, out string baseType)
        {
            typeName = null;
            baseType = null;
            if (Regex.IsMatch(line, @"^TYPE\s*\(", RegexOptions.IgnoreCase)) return false;
            Match structM = Regex.Match(line, @"^STRUCTURE\s*/\s*([A-Za-z_][A-Za-z0-9_$]*)\s*/$", RegexOptions.IgnoreCase);
            if (structM.Success)
            {
                typeName = structM.Groups[1].Value;
                return true;
            }
            Match m = Regex.Match(line, @"^TYPE(?:\s*,\s*(?:PUBLIC|PRIVATE|ABSTRACT|BIND\s*\([^)]*\)|EXTENDS\s*\(\s*([A-Za-z_][A-Za-z0-9_$]*)\s*\)))*\s*(?:::|\s)\s*([A-Za-z_][A-Za-z0-9_$]*)$", RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            baseType = m.Groups[1].Success ? m.Groups[1].Value : null;
            typeName = m.Groups[2].Value;
            return true;
        }

        /// <summary>Parses a Fortran '*' length/kind specifier (e.g., *40, *ident, *(*), *(expr)) starting at '*'.</summary>
        private static string ParseAsteriskKindSpec(string s, ref int pos)
        {
            pos++;
            while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
            if (pos < s.Length && s[pos] == '(')
            {
                int close = FortranExpressionParser.FindMatchingParen(s, pos);
                if (close > pos)
                {
                    string spec = s.Substring(pos + 1, close - pos - 1).Trim();
                    pos = close + 1;
                    return spec;
                }
                return null;
            }

            int start = pos;
            if (pos < s.Length && s[pos] == '*')
            {
                pos++;
            }
            else if (pos < s.Length && (char.IsLetter(s[pos]) || s[pos] == '_'))
            {
                while (pos < s.Length && (char.IsLetterOrDigit(s[pos]) || s[pos] == '_' || s[pos] == '$')) pos++;
            }
            else
            {
                while (pos < s.Length && char.IsDigit(s[pos])) pos++;
            }
            return pos > start ? s.Substring(start, pos - start) : null;
        }

        private bool TryParseDeclaration(string line, out List<VariableInfo> results)
        {
            results = new List<VariableInfo>();
            string s = line.Trim();

            // DEC RECORD /structName/ var1, var2 (whitespace after second / is optional)
            Match recM = Regex.Match(s, @"^RECORD\s*/\s*([A-Za-z_][A-Za-z0-9_$]*)\s*/(?:\s*::|\s*)(.+)$", RegexOptions.IgnoreCase);
            if (recM.Success)
            {
                s = "TYPE(" + recM.Groups[1].Value.Trim() + ") :: " + recM.Groups[2].Value.Trim();
            }

            // Fortran 2003 PROCEDURE(iface), ... :: var => null()
            Match procM = Regex.Match(s, @"^PROCEDURE\s*(?:\(\s*([A-Za-z_][A-Za-z0-9_$]*)\s*\))?(.*)$", RegexOptions.IgnoreCase);
            if (procM.Success && !IsModuleProcedureLine(s))
            {
                string ifaceRaw = procM.Groups[1].Success ? procM.Groups[1].Value.Trim() : null;
                string procRest = procM.Groups[2].Value.Trim();
                if (procRest.Contains("::"))
                {
                    int sep = procRest.IndexOf("::", StringComparison.Ordinal);
                    string pAttr = procRest.Substring(0, sep);
                    string pVars = procRest.Substring(sep + 2).Trim();
                    bool pPtr = Regex.IsMatch(pAttr, @"\bPOINTER\b", RegexOptions.IgnoreCase);
                    bool pPriv = Regex.IsMatch(pAttr, @"\bPRIVATE\b", RegexOptions.IgnoreCase);
                    bool pPub = Regex.IsMatch(pAttr, @"\bPUBLIC\b", RegexOptions.IgnoreCase);
                    bool pOpt = Regex.IsMatch(pAttr, @"\bOPTIONAL\b", RegexOptions.IgnoreCase);
                    string csIface = !string.IsNullOrEmpty(ifaceRaw) ? FortranIdentifierHelper.SanitizeTypeOrNamespaceName(ifaceRaw) : "Action";
                    foreach (string pDecl in FortranExpressionParser.SplitTopLevel(pVars, ','))
                    {
                        string pItem = pDecl.Trim();
                        if (string.IsNullOrEmpty(pItem)) continue;
                        string pInit = null;
                        int arrIdx = FindTopLevelPointerArrow(pItem);
                        if (arrIdx > 0) { pInit = pItem.Substring(arrIdx + 2).Trim(); pItem = pItem.Substring(0, arrIdx).Trim(); }
                        int peqIdx = FortranExpressionParser.FindAssignmentEquals(pItem);
                        if (peqIdx > 0) { pInit = pItem.Substring(peqIdx + 1).Trim(); pItem = pItem.Substring(0, peqIdx).Trim(); }
                        if (!Regex.IsMatch(pItem, @"^[A-Za-z_][A-Za-z0-9_$]*$")) continue;
                        results.Add(new VariableInfo
                        {
                            RawName = pItem,
                            Name = FortranIdentifierHelper.SanitizeIdentifier(pItem),
                            CSharpType = csIface,
                            IsProcedurePointer = true,
                            ProcedureInterfaceName = ifaceRaw,
                            IsPointer = pPtr,
                            IsPrivate = pPriv,
                            IsPublic = pPub,
                            IsOptional = pOpt,
                            IsExternal = true,
                            InitialValue = pInit
                        });
                    }
                    return results.Count > 0;
                }
            }

            Match m = Regex.Match(s, @"^(INTEGER|REAL|DOUBLE\s*PRECISION|DOUBLE\s*COMPLEX|LOGICAL|CHARACTER|COMPLEX|TYPE|CLASS)\b", RegexOptions.IgnoreCase);
            if (!m.Success) return false;

            string baseTypeRaw = m.Groups[1].Value;
            int pos = m.Length;
            while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;

            string kindSpec = null;
            if (pos < s.Length && s[pos] == '(')
            {
                int close = FortranExpressionParser.FindMatchingParen(s, pos);
                if (close < 0) return false;
                kindSpec = s.Substring(pos + 1, close - pos - 1).Trim();
                pos = close + 1;
                if (string.Equals(baseTypeRaw, "TYPE", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(baseTypeRaw, "CLASS", StringComparison.OrdinalIgnoreCase))
                {
                    baseTypeRaw = baseTypeRaw + "(" + kindSpec + ")";
                    kindSpec = null;
                }
            }
            else if (pos < s.Length && s[pos] == '*')
            {
                kindSpec = ParseAsteriskKindSpec(s, ref pos);
            }

            string rest = s.Substring(pos).Trim();
            if (string.IsNullOrEmpty(rest) || rest.StartsWith("=")) return false;

            // Check for FUNCTION header mistaken as declaration
            if (Regex.IsMatch(rest, @"^FUNCTION\b", RegexOptions.IgnoreCase)) return false;

            string attrPart = string.Empty, varPart = rest;
            int sepIdx = rest.IndexOf("::", StringComparison.Ordinal);
            if (sepIdx >= 0) { attrPart = rest.Substring(0, sepIdx); varPart = rest.Substring(sepIdx + 2).Trim(); }
            else
            {
                // Ensure no leading attribute comma without ::
                if (rest.StartsWith(",")) return false;
            }

            string csharpType = MapFortranType(baseTypeRaw, kindSpec, out bool isDerivedType);
            bool isComplex = csharpType == "FortranComplex";
            string charLenExpr = null;
            int charLength = csharpType == "string" ? ParseCharacterLength(kindSpec, out charLenExpr) : 0;

            bool isConst = Regex.IsMatch(attrPart, @"\bPARAMETER\b", RegexOptions.IgnoreCase);
            bool isAllocatable = Regex.IsMatch(attrPart, @"\bALLOCATABLE\b", RegexOptions.IgnoreCase);
            bool isPointer = Regex.IsMatch(attrPart, @"\bPOINTER\b", RegexOptions.IgnoreCase);
            bool isTarget = Regex.IsMatch(attrPart, @"\bTARGET\b", RegexOptions.IgnoreCase);
            bool isOptional = Regex.IsMatch(attrPart, @"\bOPTIONAL\b", RegexOptions.IgnoreCase);
            bool isSave = Regex.IsMatch(attrPart, @"\bSAVE\b", RegexOptions.IgnoreCase);
            bool isPrivate = Regex.IsMatch(attrPart, @"\bPRIVATE\b", RegexOptions.IgnoreCase);
            bool isPublic = Regex.IsMatch(attrPart, @"\bPUBLIC\b", RegexOptions.IgnoreCase);
            bool isExternal = Regex.IsMatch(attrPart, @"\bEXTERNAL\b", RegexOptions.IgnoreCase);
            bool isAssumedLen = csharpType == "string" && IsAssumedLengthSpec(kindSpec);

            string intent = string.Empty;
            Match intentMatch = Regex.Match(attrPart, @"INTENT\s*\(\s*(INOUT|IN|OUT)\s*\)", RegexOptions.IgnoreCase);
            if (intentMatch.Success) intent = intentMatch.Groups[1].Value.ToUpperInvariant();

            List<ArrayDimension> attrDimensions = ExtractAttributeDimension(attrPart);

            foreach (string decl in SplitTopLevelDeclItems(varPart))
            {
                string item = decl.Trim();
                if (string.IsNullOrEmpty(item)) continue;

                string initVal = null;
                int eqIdx = FortranExpressionParser.FindAssignmentEquals(item);
                int arrowIdx = FindTopLevelPointerArrow(item);
                if (arrowIdx > 0 && (eqIdx < 0 || arrowIdx < eqIdx))
                {
                    initVal = item.Substring(arrowIdx + 2).Trim();
                    item = item.Substring(0, arrowIdx).Trim();
                }
                else if (eqIdx > 0)
                {
                    initVal = item.Substring(eqIdx + 1).Trim();
                    item = item.Substring(0, eqIdx).Trim();
                }
                else
                {
                    // Check DATA-style / val / inline initializer
                    int s1 = FindTopLevelSlash(item, 0);
                    if (s1 > 0)
                    {
                        int s2 = FindTopLevelSlash(item, s1 + 1);
                        if (s2 > s1)
                        {
                            initVal = item.Substring(s1 + 1, s2 - s1 - 1).Trim();
                            item = item.Substring(0, s1).Trim();
                        }
                    }
                }

                string name = item;
                List<ArrayDimension> dims = attrDimensions;
                int itemCharLen = charLength;
                string itemCharLenExpr = charLenExpr;
                bool itemAssumedLen = isAssumedLen;

                if (csharpType == "string")
                {
                    Match tailLen = Regex.Match(item, @"^(.+?)\s*\*\s*(\(\s*\*\s*\)|\(\s*[^)]+\s*\)|[A-Za-z_][A-Za-z0-9_$]*|\d+)$");
                    if (tailLen.Success)
                    {
                        item = tailLen.Groups[1].Value.Trim();
                        name = item;
                        string spec = tailLen.Groups[2].Value;
                        itemAssumedLen = IsAssumedLengthSpec(spec);
                        itemCharLen = itemAssumedLen ? 0 : ParseCharacterLength(spec, out itemCharLenExpr);
                    }
                }

                int arrOpen = item.IndexOf('(');
                if (arrOpen > 0)
                {
                    int arrClose = FortranExpressionParser.FindMatchingParen(item, arrOpen);
                    if (arrClose == item.Length - 1)
                    {
                        name = item.Substring(0, arrOpen).Trim();
                        dims = FortranExpressionParser.ParseArrayDimensions(item.Substring(arrOpen + 1, arrClose - arrOpen - 1));
                    }
                }

                if (!Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_$]*$")) return false;

                results.Add(new VariableInfo
                {
                    RawName = name,
                    Name = FortranIdentifierHelper.SanitizeIdentifier(name),
                    CSharpType = csharpType,
                    CharLength = itemCharLen,
                    CharLengthExpr = itemCharLenExpr,
                    IsAssumedCharLength = itemAssumedLen,
                    IsDerivedType = isDerivedType,
                    IsComplex = isComplex,
                    IsArray = dims != null && dims.Count > 0,
                    IsAllocatable = isAllocatable,
                    IsPointer = isPointer,
                    IsTarget = isTarget,
                    IsOptional = isOptional,
                    IsSave = isSave,
                    IsConst = isConst,
                    IsPrivate = isPrivate,
                    IsPublic = isPublic,
                    IsExternal = isExternal,
                    Dimensions = dims,
                    Intent = intent,
                    InitialValue = initVal
                });
            }

            return results.Count > 0;
        }

        private static List<string> SplitTopLevelDeclItems(string s)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(s)) return result;
            int p = 0, b = 0, start = 0;
            bool inS = false, inD = false, inSlashInit = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inS) { if (c == '\'') { if (i + 1 < s.Length && s[i + 1] == '\'') { i++; continue; } inS = false; } }
                else if (inD) { if (c == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { i++; continue; } inD = false; } }
                else if (c == '\'') inS = true;
                else if (c == '"') inD = true;
                else if (c == '(') p++;
                else if (c == ')') p = Math.Max(0, p - 1);
                else if (c == '[') b++;
                else if (c == ']') b = Math.Max(0, b - 1);
                else if (c == '/' && p == 0 && b == 0)
                {
                    if (inSlashInit) inSlashInit = false;
                    else if (FindTopLevelSlash(s, i + 1) > i) inSlashInit = true;
                }
                else if (c == ',' && p == 0 && b == 0 && !inSlashInit)
                {
                    result.Add(s.Substring(start, i - start));
                    start = i + 1;
                }
            }
            result.Add(s.Substring(start));
            return result;
        }

        private static List<ArrayDimension> ExtractAttributeDimension(string attrPart)
        {
            Match m = Regex.Match(attrPart, @"\bDIMENSION\s*\(", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            int openIdx = attrPart.IndexOf('(', m.Index);
            int closeIdx = FortranExpressionParser.FindMatchingParen(attrPart, openIdx);
            if (closeIdx <= openIdx) return null;
            return FortranExpressionParser.ParseArrayDimensions(attrPart.Substring(openIdx + 1, closeIdx - openIdx - 1));
        }

        private static bool IsAssumedLengthSpec(string kindSpec)
        {
            return !string.IsNullOrWhiteSpace(kindSpec) && kindSpec.IndexOf('*') >= 0;
        }

        private int ParseCharacterLength(string kindSpec, out string lenExpr)
        {
            lenExpr = null;
            if (string.IsNullOrWhiteSpace(kindSpec)) return 0;
            string s = kindSpec.Trim();
            if (s.StartsWith("(") && s.EndsWith(")"))
                s = s.Substring(1, s.Length - 2).Trim();

            string target = null;
            foreach (string part in FortranExpressionParser.SplitTopLevel(s, ','))
            {
                string pt = part.Trim();
                Match km = Regex.Match(pt, @"^KIND\s*=", RegexOptions.IgnoreCase);
                if (km.Success) continue;
                Match lm = Regex.Match(pt, @"^LEN\s*=\s*(.+)$", RegexOptions.IgnoreCase);
                if (lm.Success) { target = lm.Groups[1].Value.Trim(); break; }
                if (target == null) target = pt;
            }
            if (string.IsNullOrWhiteSpace(target)) return 0;
            if (target == "*" || target == ":") return 0;
            if (int.TryParse(target, out int len)) return len;
            lenExpr = target;
            return 0;
        }

        private string MapFortranType(string baseType, string kindSpec)
        {
            return MapFortranType(baseType, kindSpec, out _);
        }

        private string MapFortranType(string baseType, string kindSpec, out bool isDerivedType)
        {
            isDerivedType = false;
            string clean = Regex.Replace(baseType, @"\s+", " ").Trim();
            Match typeMatch = Regex.Match(clean, @"^(?:TYPE|CLASS)\s*\(\s*([A-Za-z_][A-Za-z0-9_$]*)\s*\)$", RegexOptions.IgnoreCase);
            if (typeMatch.Success)
            {
                string rawT = typeMatch.Groups[1].Value;
                if (RewriteInteropPointers && string.Equals(rawT, "c_ptr", StringComparison.OrdinalIgnoreCase))
                    return "c_ptr";
                isDerivedType = true;
                return FortranIdentifierHelper.SanitizeTypeOrNamespaceName(rawT);
            }

            string upper = clean.ToUpperInvariant();
            if (upper == "INTEGER") return "int";
            if (upper == "DOUBLE PRECISION" || upper == "DOUBLEPRECISION") return "double";
            if (upper == "LOGICAL") return "bool";
            if (upper == "CHARACTER") return "string";
            if (upper == "COMPLEX" || upper == "DOUBLE COMPLEX" || upper == "DOUBLECOMPLEX") return "FortranComplex";
            if (upper == "REAL")
            {
                if (!string.IsNullOrWhiteSpace(kindSpec) &&
                    (kindSpec.IndexOf("8", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     kindSpec.IndexOf("dp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     kindSpec.IndexOf("64", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     kindSpec.IndexOf("15", StringComparison.OrdinalIgnoreCase) >= 0))
                    return "double";
                return MapRealToFloat ? "float" : "double";
            }
            return MapRealToFloat ? "float" : "double";
        }

        private static bool IsModuleProcedureLine(string line)
        {
            return Regex.IsMatch(line.Trim(), @"^MODULE\s+PROCEDURE\b", RegexOptions.IgnoreCase);
        }

        private static int FindTopLevelContainsIndex(List<string> lines)
        {
            int depth = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (Regex.IsMatch(t, @"^(?:ABSTRACT\s+)?INTERFACE\b", RegexOptions.IgnoreCase) ||
                    TryParseTypeStart(t, out _, out _))
                {
                    depth++;
                }
                else if (Regex.IsMatch(t, @"^END\s*(?:INTERFACE|TYPE|STRUCTURE)\b", RegexOptions.IgnoreCase))
                {
                    depth = Math.Max(0, depth - 1);
                }
                else if (depth == 0 && Regex.IsMatch(t, @"^CONTAINS$", RegexOptions.IgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        private static void SplitInternalContains(List<string> body, out List<string> mainBody, out List<string> internalProcs)
        {
            int cIdx = FindTopLevelContainsIndex(body);
            if (cIdx >= 0)
            {
                mainBody = body.GetRange(0, cIdx);
                internalProcs = body.GetRange(cIdx + 1, body.Count - cIdx - 1);
            }
            else
            {
                mainBody = body;
                internalProcs = new List<string>();
            }
        }

        private static int FindBlockEnd(List<string> lines, int startIndex, string blockType)
        {
            if (string.Equals(blockType, "TYPE", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = startIndex + 1; i < lines.Count; i++)
                    if (Regex.IsMatch(lines[i].Trim(), @"^END\s*(?:TYPE|STRUCTURE)(?:\s+\w+)?$", RegexOptions.IgnoreCase)) return i;
                return lines.Count;
            }
            if (string.Equals(blockType, "INTERFACE", StringComparison.OrdinalIgnoreCase))
            {
                bool isInterfaceTo = Regex.IsMatch(lines[startIndex].Trim(), @"^INTERFACE\s+TO\b", RegexOptions.IgnoreCase);
                int depth = 1;
                for (int i = startIndex + 1; i < lines.Count; i++)
                {
                    string t = lines[i].Trim();
                    if (Regex.IsMatch(t, @"^(?:ABSTRACT\s+)?INTERFACE\b", RegexOptions.IgnoreCase)) depth++;
                    else if (Regex.IsMatch(t, @"^END\s*INTERFACE(?:\s+.+)?$", RegexOptions.IgnoreCase) ||
                             (isInterfaceTo && depth == 1 && Regex.IsMatch(t, @"^END(?:\s*(?:FUNCTION|SUBROUTINE)(?:\s+[A-Za-z_][A-Za-z0-9_$]*)?)?$", RegexOptions.IgnoreCase)))
                    {
                        depth--;
                        if (depth == 0) return i;
                    }
                }
                return lines.Count;
            }

            // Track nested SUBROUTINE/FUNCTION/MODULE/PROGRAM/INTERFACE blocks cleanly
            int procDepth = 1;
            int nonProcDepth = 0; // TYPE / INTERFACE
            int interfaceToDepth = 0; // Legacy MS/DEC INTERFACE TO ... END
            for (int i = startIndex + 1; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (string.IsNullOrEmpty(t) || t.StartsWith("//")) continue;

                if (Regex.IsMatch(t, @"^INTERFACE\s+TO\b", RegexOptions.IgnoreCase))
                {
                    interfaceToDepth++;
                    continue;
                }
                if (interfaceToDepth > 0)
                {
                    if (Regex.IsMatch(t, @"^END(?:\s*(?:INTERFACE|FUNCTION|SUBROUTINE)(?:\s+[A-Za-z_][A-Za-z0-9_$]*)?)?$", RegexOptions.IgnoreCase))
                    {
                        interfaceToDepth--;
                    }
                    continue;
                }

                if (Regex.IsMatch(t, @"^(?:ABSTRACT\s+)?INTERFACE\b", RegexOptions.IgnoreCase) ||
                    TryParseTypeStart(t, out _, out _))
                {
                    nonProcDepth++;
                    continue;
                }
                if (Regex.IsMatch(t, @"^END\s*(?:INTERFACE|TYPE|STRUCTURE)(?:\s+.+)?$", RegexOptions.IgnoreCase))
                {
                    nonProcDepth = Math.Max(0, nonProcDepth - 1);
                    continue;
                }

                if ((ModuleStartRegex.IsMatch(t) && !IsModuleProcedureLine(t)) ||
                    ProgramStartRegex.IsMatch(t) ||
                    TryParseSubroutineHeader(t, out _, out _) ||
                    TryParseFunctionHeader(t, out _, out _, out _, out _, out _))
                {
                    procDepth++;
                    continue;
                }

                if (Regex.IsMatch(t, @"^END(?:\s*(?:MODULE|PROGRAM|SUBROUTINE|FUNCTION)(?:\s+[A-Za-z_][A-Za-z0-9_$]*)?)?$", RegexOptions.IgnoreCase))
                {
                    if (nonProcDepth > 0 && !t.Equals("END", StringComparison.OrdinalIgnoreCase))
                    {
                        // Explicit END SUBROUTINE inside INTERFACE block
                        procDepth = Math.Max(1, procDepth - 1);
                        continue;
                    }
                    procDepth--;
                    if (procDepth == 0) return i;
                }
            }
            return lines.Count;
        }


        private static IEnumerable<string> ExtractUseSymbols(string clause)
        {
            string c = clause.Trim();
            Match om = Regex.Match(c, @"^ONLY\s*:\s*(.*)$", RegexOptions.IgnoreCase);
            string items = om.Success ? om.Groups[1].Value : c;
            foreach (string raw in FortranExpressionParser.SplitTopLevel(items, ','))
            {
                string t = raw.Trim();
                if (string.IsNullOrEmpty(t)) continue;
                int arrow = t.IndexOf("=>", StringComparison.Ordinal);
                yield return arrow > 0 ? t.Substring(arrow + 2).Trim() : t;
            }
        }

        private void AppendIndented(StringBuilder sb, int level, string text)
        {
            sb.Append(new string(' ', level * 4)).AppendLine(text);
        }

        private static List<VariableInfo> SortLocalVariablesByDependency(IEnumerable<VariableInfo> vars)
        {
            var list = vars.ToList();
            var byKey = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in list)
            {
                if (!string.IsNullOrEmpty(v.RawName)) byKey[v.RawName] = v;
                if (!string.IsNullOrEmpty(v.Name)) byKey[v.Name] = v;
            }

            var result = new List<VariableInfo>(list.Count);
            var visited = new HashSet<VariableInfo>();
            var visiting = new HashSet<VariableInfo>();

            Action<VariableInfo> visit = null;
            visit = item =>
            {
                if (item == null || visited.Contains(item)) return;
                if (!visiting.Add(item)) return;

                var exprs = new List<string>();
                if (!string.IsNullOrEmpty(item.InitialValue)) exprs.Add(item.InitialValue);
                if (!string.IsNullOrEmpty(item.CharLengthExpr)) exprs.Add(item.CharLengthExpr);
                if (item.Dimensions != null)
                {
                    foreach (var d in item.Dimensions)
                    {
                        if (!string.IsNullOrEmpty(d.LowerBound)) exprs.Add(d.LowerBound);
                        if (!string.IsNullOrEmpty(d.UpperBound)) exprs.Add(d.UpperBound);
                    }
                }

                foreach (string ex in exprs)
                {
                    foreach (Match m in Regex.Matches(ex, @"[A-Za-z_][A-Za-z0-9_$]*"))
                    {
                        if (byKey.TryGetValue(m.Value, out VariableInfo dep) && dep != item)
                            visit(dep);
                    }
                }

                visiting.Remove(item);
                if (visited.Add(item)) result.Add(item);
            };

            var baseOrder = list.OrderBy(x => x.IsConst ? 0 : (!x.IsArray && x.CSharpType != "string" && !x.IsDerivedType ? 1 : (!x.IsArray ? 2 : 3)));
            foreach (var v in baseOrder) visit(v);
            return result;
        }

        private void EmitUnresolvedInterfaceStubs(StringBuilder sb, SymbolContext context)
        {
            if (context == null || context.UnresolvedInterfaceProcs.Count == 0) return;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var extSig in context.UnresolvedInterfaceProcs)
            {
                string stubKey = (context.CurrentNamespace ?? "") + "::" + (context.CurrentClass ?? "") + "::" + extSig.Name + "::" + extSig.Parameters.Count;
                if (!_emittedStubKeys.Add(stubKey)) continue;
                string extRet = extSig.IsFunction
                    ? QualifyTypeForEmit(context, extSig.ReturnElementType ?? extSig.ReturnType, extSig.IsReturnArray, extSig.ReturnRank)
                    : "void";
                AppendIndented(sb, 2, "private static " + extRet + " " + extSig.Name + "(" + BuildParameterSignature(extSig, null, context) + ")");
                AppendIndented(sb, 2, "{");
                foreach (var p in extSig.Parameters)
                {
                    if (p.Modifier == "out")
                    {
                        string pt = QualifyTypeForEmit(context, p.ElementType ?? p.CSharpType, p.IsArray, p.Rank);
                        AppendIndented(sb, 3, p.Name + " = default(" + pt + ");");
                    }
                }
                if (extSig.IsFunction) AppendIndented(sb, 3, "return default(" + extRet + ");");
                AppendIndented(sb, 2, "}");
                sb.AppendLine();
            }
        }

        private DerivedTypeInfo ResolveDerivedTypeForSig(string typeName, SubroutineSignature sig, ModuleDefinition ownerMod, out ModuleDefinition resolvedMod)
        {
            resolvedMod = null;
            if (string.IsNullOrEmpty(typeName)) return null;
            if (ownerMod != null && ownerMod.Types.TryGetValue(typeName, out DerivedTypeInfo ownDt))
            {
                resolvedMod = ownerMod;
                return ownDt;
            }
            var usedList = new List<string>();
            if (sig != null && sig.UsedModules != null) usedList.AddRange(sig.UsedModules);
            if (ownerMod != null && ownerMod.UsedModules != null) usedList.AddRange(ownerMod.UsedModules);
            string callerFile = sig != null ? sig.SourceFilePath : (ownerMod != null ? ownerMod.SourceFilePath : null);
            foreach (string u in usedList)
            {
                ModuleDefinition um = ResolveModuleDefinition(u, callerFile, new[] { typeName });
                if (um != null && um.Types.TryGetValue(typeName, out DerivedTypeInfo udt))
                {
                    resolvedMod = um;
                    return udt;
                }
            }
            DerivedTypeInfo gdt = ResolveDerivedTypeGlobal(typeName, ownerMod, callerFile);
            if (gdt != null && !string.IsNullOrEmpty(gdt.OwnerModule))
                resolvedMod = ResolveModuleDefinition(gdt.OwnerModule, callerFile, new[] { typeName });
            return gdt;
        }
    }
}
