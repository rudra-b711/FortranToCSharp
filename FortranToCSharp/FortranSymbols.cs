using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FortranToCSharp
{
    internal static class FortranIdentifierHelper
    {
        private static readonly HashSet<string> CSharpKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
            "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw",
            "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using",
            "virtual", "void", "volatile", "while"
        };

        public static string SanitizeIdentifier(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return rawName;
            string name = rawName.Trim();
            if (name.StartsWith("@")) name = name.Substring(1);
            if (name.IndexOf('$') >= 0) name = name.Replace("$", "_DLR_");
            if (name.Length > 0 && char.IsDigit(name[0])) name = "_" + name;
            return CSharpKeywords.Contains(name) ? "@" + name : name;
        }

        public static string SanitizeTypeOrNamespaceName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return "ConvertedUnit";
            string replaced = rawName.Trim();
            if (replaced.IndexOf('$') >= 0) replaced = replaced.Replace("$", "_DLR_");
            var chars = replaced.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray();
            string cleaned = new string(chars);
            if (string.IsNullOrEmpty(cleaned)) return "ConvertedUnit";
            if (char.IsDigit(cleaned[0])) cleaned = "_" + cleaned;
            return CSharpKeywords.Contains(cleaned) ? "@" + cleaned : cleaned;
        }

        public static string UnescapeIdentifier(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            return name.StartsWith("@") ? name.Substring(1) : name;
        }

        public static bool IsKeyword(string ident)
        {
            return !string.IsNullOrEmpty(ident) && CSharpKeywords.Contains(UnescapeIdentifier(ident));
        }
    }

    internal sealed class ArrayDimension
    {
        public string LowerBound { get; set; }
        public string UpperBound { get; set; }
    }

    internal sealed class SliceBounds
    {
        public string StartZeroBased { get; set; }
        public string EndZeroBased { get; set; }
        public string Step { get; set; }
    }

    internal sealed class VariableInfo
    {
        public string Name { get; set; }
        public string RawName { get; set; }
        public string CSharpType { get; set; }
        public int CharLength { get; set; }
        public string CharLengthExpr { get; set; }
        public bool IsAssumedCharLength { get; set; }
        public bool IsDerivedType { get; set; }
        public bool IsComplex { get; set; }
        public bool IsArray { get; set; }
        public bool IsAllocatable { get; set; }
        public bool IsPointer { get; set; }
        public bool IsTarget { get; set; }
        public bool IsOptional { get; set; }
        public bool IsSave { get; set; }
        public bool IsConst { get; set; }
        public bool IsExternal { get; set; }
        public bool IsPublic { get; set; }
        public bool IsPrivate { get; set; }
        public bool IsCommon { get; set; }
        public bool IsEmitConst { get; set; }
        public string CommonClassName { get; set; }
        public string Intent { get; set; }
        public string InitialValue { get; set; }
        private bool _isProcedurePointer;
        public string ProcedureInterfaceName { get; set; }
        public bool IsProcedurePointer
        {
            get { return _isProcedurePointer || !string.IsNullOrEmpty(ProcedureInterfaceName); }
            set { _isProcedurePointer = value; }
        }
        public List<ArrayDimension> Dimensions { get; set; }
        public bool IsDualRank { get; set; }
        public List<ArrayDimension> AltDimensions { get; set; }

        public int Rank { get { return Dimensions != null ? Dimensions.Count : 0; } }

        public string GetCSharpTypeName()
        {
            if (IsDualRank) return "DualRankArray<" + CSharpType + ">";
            if (!IsArray) return CSharpType;
            return Rank <= 1 ? CSharpType + "[]" : CSharpType + "[" + new string(',', Rank - 1) + "]";
        }

        public string GetPassModifier()
        {
            if (IsArray && !IsAllocatable && !IsPointer) return string.Empty;
            if (string.Equals(Intent, "IN", StringComparison.OrdinalIgnoreCase)) return string.Empty;
            if (string.Equals(Intent, "OUT", StringComparison.OrdinalIgnoreCase)) return "out";
            return "ref";
        }
    }

    internal sealed class SubroutineParameter
    {
        public string Name { get; set; }
        public string RawName { get; set; }
        public string CSharpType { get; set; }
        public string ElementType { get; set; }
        public string Modifier { get; set; }
        public bool IsArray { get; set; }
        public int Rank { get; set; }
        public bool IsOptional { get; set; }
        public bool IsExternalProc { get; set; }
        public string Intent { get; set; }
        public int CharLength { get; set; }
        public bool IsAllocatableOrPointer { get; set; }
        public string TypeOwnerModule { get; set; }
        public string TypeOwnerNamespace { get; set; }
    }

    internal sealed class SubroutineSignature
    {
        public string Name { get; set; }
        public string RawName { get; set; }
        public string OwnerModule { get; set; }
        public string OwnerNamespace { get; set; }
        public string OwnerClass { get; set; }
        public string SourceFilePath { get; set; }
        public bool IsFunction { get; set; }
        public string ReturnType { get; set; }
        public string ReturnElementType { get; set; }
        public bool IsReturnArray { get; set; }
        public int ReturnRank { get; set; }
        public List<SubroutineParameter> Parameters { get; set; }
        public bool HasOptionalParameters { get { return Parameters.Any(p => p.IsOptional); } }
        public List<string> UsedModules { get; set; }
        public SubroutineSignature()
        {
            Parameters = new List<SubroutineParameter>();
            UsedModules = new List<string>();
        }
    }

    internal sealed class DerivedTypeInfo
    {
        public string Name { get; set; }
        public string RawName { get; set; }
        public string OwnerModule { get; set; }
        public string OwnerNamespace { get; set; }
        public string BaseTypeName { get; set; }
        public bool IsReferenceType { get; set; }
        public List<VariableInfo> Fields { get; set; }
        public Dictionary<string, string> TypeBoundProcedures { get; set; }
        public DerivedTypeInfo()
        {
            Fields = new List<VariableInfo>();
            TypeBoundProcedures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    internal sealed class CommonBlockInfo
    {
        public string BlockName { get; set; }
        public string ClassName { get; set; }
        public string NamespaceName { get; set; }
        public Dictionary<string, VariableInfo> Variables { get; set; }
        public List<VariableInfo> OrderedVariables { get; set; }

        public CommonBlockInfo()
        {
            Variables = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            OrderedVariables = new List<VariableInfo>();
        }
    }

    internal sealed class ModuleDefinition
    {
        public string Name { get; set; }
        public string CSharpClassName { get; set; }
        public string NamespaceName { get; set; }
        public string SourceFilePath { get; set; }
        public Dictionary<string, VariableInfo> Vars { get; set; }
        public Dictionary<string, SubroutineSignature> Subroutines { get; set; }
        public Dictionary<string, DerivedTypeInfo> Types { get; set; }
        public Dictionary<string, List<string>> GenericInterfaces { get; set; }
        public Dictionary<string, SubroutineSignature> AbstractInterfaces { get; set; }
        public Dictionary<string, SubroutineSignature> ExternalInterfaces { get; set; }
        public Dictionary<string, string> GenericOperators { get; set; }
        public List<string> UsedModules { get; set; }

        public ModuleDefinition()
        {
            Vars = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            Subroutines = new Dictionary<string, SubroutineSignature>(StringComparer.OrdinalIgnoreCase);
            Types = new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
            GenericInterfaces = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            AbstractInterfaces = new Dictionary<string, SubroutineSignature>(StringComparer.OrdinalIgnoreCase);
            ExternalInterfaces = new Dictionary<string, SubroutineSignature>(StringComparer.OrdinalIgnoreCase);
            GenericOperators = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            UsedModules = new List<string>();
        }
    }

    internal sealed class ImplicitRule
    {
        public char StartChar { get; set; }
        public char EndChar { get; set; }
        public string CSharpType { get; set; }
    }

    internal sealed class SelectCaseFrame
    {
        public bool HasOpenCase { get; set; }
        public bool HasOpenScope { get; set; }
        public int BaseIndent { get; set; }
        public string SelectorType { get; set; }
        public bool IsStringSelector { get { return SelectorType == "string"; } }
        public string ConstructName { get; set; }
    }

    internal sealed class BlockFrame
    {
        public string Kind { get; set; } // "IF", "DO", "DO_LABEL", "WHERE", "SELECT"
        public string ConstructName { get; set; }
        public string TargetLabel { get; set; }
        public string ExitLabel { get; set; }
        public string CycleLabel { get; set; }
        public string WhereMaskVar { get; set; }
        public string WhereLoopVar { get; set; }
        public List<string> WhereBounds { get; set; }
        public int BaseIndent { get; set; }
    }

    internal sealed class ProjectMembershipIndex
    {
        private readonly Dictionary<string, HashSet<string>> _fileToProjects = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HashSet<string>> _projectDefines = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<string>> _filesByName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _includeDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _rootDir;
        private int _vfprojCount;

        public bool HasProjects => _vfprojCount > 0;

        public bool ContainsFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            return _fileToProjects.ContainsKey(SafeFullPath(filePath));
        }

        public void IndexDirectory(string rootDir)
        {
            _rootDir = string.IsNullOrWhiteSpace(rootDir) ? null : Path.GetFullPath(rootDir);
            _vfprojCount = 0;
            _fileToProjects.Clear();
            _projectDefines.Clear();
            _filesByName.Clear();
            _includeDirs.Clear();
            if (string.IsNullOrEmpty(_rootDir) || !Directory.Exists(_rootDir)) return;

            try
            {
                foreach (string vfproj in Directory.GetFiles(_rootDir, "*.vfproj", SearchOption.AllDirectories))
                {
                    ParseVfProj(vfproj);
                }

                foreach (string f in Directory.GetFiles(_rootDir, "*.*", SearchOption.AllDirectories))
                {
                    if (f.IndexOf(Path.DirectorySeparatorChar + "ConvertedCSharp" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    string fn = Path.GetFileName(f);
                    if (!_filesByName.TryGetValue(fn, out List<string> flist))
                    {
                        flist = new List<string>();
                        _filesByName[fn] = flist;
                    }
                    flist.Add(f);
                }
            }
            catch { }
        }

        private void ParseVfProj(string vfprojPath)
        {
            try
            {
                string projDir = Path.GetDirectoryName(vfprojPath);
                string projId = Path.GetFullPath(vfprojPath);
                XDocument doc = XDocument.Load(vfprojPath);
                _vfprojCount++;
                var defines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (XElement tool in doc.Descendants("Tool"))
                {
                    XAttribute toolName = tool.Attribute("Name");
                    if (toolName == null || !string.Equals(toolName.Value, "VFFortranCompilerTool", StringComparison.OrdinalIgnoreCase))
                        continue;
                    XAttribute defAttr = tool.Attribute("PreprocessorDefinitions");
                    if (defAttr != null && !string.IsNullOrWhiteSpace(defAttr.Value))
                    {
                        foreach (string rawDef in defAttr.Value.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string d = rawDef.Trim();
                            if (!string.IsNullOrEmpty(d) && d != "_DEBUG" && d != "NDEBUG") defines.Add(d);
                        }
                    }

                    XAttribute incAttr = tool.Attribute("AdditionalIncludeDirectories");
                    if (incAttr != null && !string.IsNullOrWhiteSpace(incAttr.Value))
                    {
                        foreach (string rawInc in incAttr.Value.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string cleaned = rawInc.Trim().Trim('"');
                            if (string.IsNullOrEmpty(cleaned) || cleaned.Contains("$(")) continue;
                            try
                            {
                                string fullDir = Path.GetFullPath(Path.Combine(projDir, cleaned));
                                if (Directory.Exists(fullDir)) _includeDirs.Add(fullDir);
                            }
                            catch { }
                        }
                    }
                }
                if (defines.Count > 0) _projectDefines[projId] = defines;

                foreach (XElement el in doc.Descendants("File"))
                {
                    XAttribute relAttr = el.Attribute("RelativePath");
                    if (relAttr == null || string.IsNullOrWhiteSpace(relAttr.Value)) continue;
                    string rel = relAttr.Value.Replace('/', Path.DirectorySeparatorChar);
                    string full;
                    try { full = Path.GetFullPath(Path.Combine(projDir, rel)); }
                    catch { continue; }
                    HashSet<string> set;
                    if (!_fileToProjects.TryGetValue(full, out set))
                    {
                        set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        _fileToProjects[full] = set;
                    }
                    set.Add(projId);
                }
            }
            catch { }
        }

        public List<string> GetDefinesForFile(string filePath)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(filePath)) return result.ToList();
            string full = SafeFullPath(filePath);
            HashSet<string> projs;
            if (_fileToProjects.TryGetValue(full, out projs) && projs.Count == 1)
            {
                foreach (string p in projs)
                {
                    if (_projectDefines.TryGetValue(p, out HashSet<string> defs))
                    {
                        foreach (string d in defs) result.Add(d);
                    }
                }
            }
            return result.ToList();
        }

        public bool ShareProject(string fileA, string fileB)
        {
            if (string.IsNullOrEmpty(fileA) || string.IsNullOrEmpty(fileB)) return false;
            string fullA = SafeFullPath(fileA);
            string fullB = SafeFullPath(fileB);
            HashSet<string> projsA, projsB;
            if (!_fileToProjects.TryGetValue(fullA, out projsA) || !_fileToProjects.TryGetValue(fullB, out projsB))
                return false;
            return projsA.Any(p => projsB.Contains(p));
        }

        public string ComputeUniqueNamespace(string sourceFilePath, string baseScopeName, HashSet<string> usedKeys)
        {
            if (string.IsNullOrWhiteSpace(sourceFilePath) || string.IsNullOrWhiteSpace(_rootDir))
                return "ConvertedFortran";

            string full = SafeFullPath(sourceFilePath);
            string relDir = string.Empty;
            if (full.StartsWith(_rootDir, StringComparison.OrdinalIgnoreCase))
            {
                string rel = full.Substring(_rootDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                relDir = Path.GetDirectoryName(rel) ?? string.Empty;
            }
            else
            {
                relDir = Path.GetFileName(Path.GetDirectoryName(full) ?? string.Empty) ?? string.Empty;
            }

            var parts = relDir.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)
                              .Select(FortranIdentifierHelper.SanitizeTypeOrNamespaceName)
                              .ToList();
            string ns = parts.Count == 0 ? "ConvertedFortran.Root" : ("ConvertedFortran." + string.Join(".", parts));

            if (usedKeys != null)
            {
                string key = ns + "::" + baseScopeName;
                if (usedKeys.Contains(key))
                {
                    string fileTag = FortranIdentifierHelper.SanitizeTypeOrNamespaceName(Path.GetFileNameWithoutExtension(full));
                    ns = ns + "_" + fileTag;
                    key = ns + "::" + baseScopeName;
                    int suffix = 2;
                    while (usedKeys.Contains(key))
                    {
                        ns = ns + "_" + suffix++;
                        key = ns + "::" + baseScopeName;
                    }
                }
                usedKeys.Add(key);
            }
            return ns;
        }

        public static string SafeFullPath(string p)
        {
            try { return Path.GetFullPath(p); }
            catch { return p ?? string.Empty; }
        }

        public string ResolveIncludeFile(string includeFile, string currentSourcePath)
        {
            if (string.IsNullOrWhiteSpace(includeFile)) return null;
            string rel = includeFile.Trim().Replace('/', Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(rel) && File.Exists(rel)) return rel;

            if (!string.IsNullOrEmpty(currentSourcePath))
            {
                string dir = Path.GetDirectoryName(currentSourcePath);
                for (int up = 0; up < 4 && !string.IsNullOrEmpty(dir); up++)
                {
                    string cand = Path.Combine(dir, rel);
                    if (File.Exists(cand)) return cand;
                    dir = Path.GetDirectoryName(dir);
                }
            }

            foreach (string incDir in _includeDirs)
            {
                string cand = Path.Combine(incDir, rel);
                if (File.Exists(cand)) return cand;
            }

            string fileName = Path.GetFileName(rel);
            if (_filesByName.TryGetValue(fileName, out List<string> matches) && matches.Count > 0)
            {
                if (matches.Count == 1) return matches[0];
                string callerDir = string.IsNullOrEmpty(currentSourcePath) ? string.Empty : (Path.GetDirectoryName(currentSourcePath) ?? string.Empty);
                return matches
                    .OrderByDescending(m => (!string.IsNullOrEmpty(currentSourcePath) && ShareProject(currentSourcePath, m) ? 1000 : 0)
                        + (string.Equals(callerDir, Path.GetDirectoryName(m) ?? string.Empty, StringComparison.OrdinalIgnoreCase) ? 300 : 0))
                    .First();
            }
            return null;
        }
    }

    internal sealed class SymbolContext
    {
        public SymbolContext ParentContext { get; set; }
        public bool IsModuleScope { get; set; }
        public string SourceFilePath { get; set; }
        public string CurrentNamespace { get; set; }
        public string CurrentClass { get; set; }
        public string CurrentModule { get; set; }
        public bool HasImplicitNone { get; set; }
        public List<ImplicitRule> ImplicitRules { get; set; }
        public Dictionary<string, VariableInfo> LocalVars { get; set; }
        public Dictionary<string, VariableInfo> ModuleVars { get; set; }
        public Dictionary<string, VariableInfo> CommonVars { get; set; }
        public Dictionary<string, DerivedTypeInfo> Types { get; set; }
        public Dictionary<string, SubroutineSignature> VisibleSubroutines { get; set; }
        public Dictionary<string, List<string>> GenericInterfaces { get; set; }
        public Dictionary<string, string> GenericOperators { get; set; }
        public Dictionary<string, string> SymbolAliases { get; set; }
        public Dictionary<string, string> ImportedCanonicalNames { get; set; }
        public Dictionary<string, string> FormatLabels { get; set; }
        public string FunctionResultFortranName { get; set; }
        public string FunctionResultCSharpName { get; set; }
        public string FunctionResultElementType { get; set; }
        public VariableInfo FunctionResultVar { get; set; }
        public Dictionary<string, ModuleDefinition> VisibleVarOwners { get; set; }
        public Dictionary<string, ModuleDefinition> VisibleSubroutineOwners { get; set; }
        public Dictionary<string, ModuleDefinition> VisibleTypeOwners { get; set; }
        public Dictionary<string, ModuleDefinition> VisibleGenericOwners { get; set; }
        public Dictionary<string, SubroutineSignature> AbstractInterfaces { get; set; }
        public Dictionary<string, ModuleDefinition> VisibleAbstractInterfaceOwners { get; set; }
        public HashSet<string> ReferencedExternalModules { get; set; }
        public HashSet<string> ReferencedExternalClasses { get; set; }
        public List<SubroutineSignature> UnresolvedInterfaceProcs { get; set; }
        public HashSet<string> CrayPointerProcs { get; set; }


        public SymbolContext(
            string sourceFilePath,
            string currentNamespace,
            string currentClass,
            string currentModule,
            Dictionary<string, VariableInfo> localVars,
            Dictionary<string, VariableInfo> moduleVars,
            Dictionary<string, VariableInfo> commonVars,
            Dictionary<string, DerivedTypeInfo> types,
            Dictionary<string, SubroutineSignature> visibleSubroutines,
            Dictionary<string, List<string>> genericInterfaces,
            Dictionary<string, string> symbolAliases,
            Dictionary<string, string> importedCanonicalNames,
            Dictionary<string, string> formatLabels)
        {
            SourceFilePath = sourceFilePath;
            CurrentNamespace = string.IsNullOrEmpty(currentNamespace) ? "ConvertedFortran" : currentNamespace;
            CurrentClass = currentClass;
            CurrentModule = currentModule;
            ImplicitRules = new List<ImplicitRule>();
            LocalVars = localVars ?? new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            ModuleVars = moduleVars ?? new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            CommonVars = commonVars ?? new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
            Types = types ?? new Dictionary<string, DerivedTypeInfo>(StringComparer.OrdinalIgnoreCase);
            VisibleSubroutines = visibleSubroutines ?? new Dictionary<string, SubroutineSignature>(StringComparer.OrdinalIgnoreCase);
            GenericInterfaces = genericInterfaces ?? new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            GenericOperators = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            AbstractInterfaces = new Dictionary<string, SubroutineSignature>(StringComparer.OrdinalIgnoreCase);
            VisibleVarOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            VisibleSubroutineOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            VisibleTypeOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            VisibleGenericOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            VisibleAbstractInterfaceOwners = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
            SymbolAliases = symbolAliases ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ImportedCanonicalNames = importedCanonicalNames ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            FormatLabels = formatLabels ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ReferencedExternalModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReferencedExternalClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            UnresolvedInterfaceProcs = new List<SubroutineSignature>();
            CrayPointerProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        public string ResolveAlias(string name)
        {
            string target;
            if (SymbolAliases.TryGetValue(name, out target)) return target;
            if (ParentContext != null) return ParentContext.ResolveAlias(name);
            return name;
        }

        public bool EffectiveHasImplicitNone
        {
            get { return HasImplicitNone || (ParentContext != null && ParentContext.EffectiveHasImplicitNone); }
        }

        public string ResolveOperatorFunction(string opText)
        {
            if (string.IsNullOrWhiteSpace(opText)) return null;
            string fn;
            if (GenericOperators.TryGetValue(opText.Trim(), out fn)) return fn;
            if (ParentContext != null) return ParentContext.ResolveOperatorFunction(opText);
            return null;
        }

        public bool ContainsLocalOrParentCSharpName(string csName)
        {
            string target = FortranIdentifierHelper.UnescapeIdentifier(csName ?? string.Empty);
            SymbolContext cur = this;
            while (cur != null && !cur.IsModuleScope)
            {
                if (!string.IsNullOrEmpty(cur.FunctionResultCSharpName) &&
                    string.Equals(FortranIdentifierHelper.UnescapeIdentifier(cur.FunctionResultCSharpName), target, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (cur.LocalVars != null)
                {
                    foreach (var v in cur.LocalVars.Values)
                    {
                        if (string.Equals(FortranIdentifierHelper.UnescapeIdentifier(v.Name), target, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
                cur = cur.ParentContext;
            }
            return false;
        }

        public VariableInfo ResolveVar(string name)
        {
            return ResolveVar(name, out _);
        }

        public VariableInfo ResolveVar(string name, out ModuleDefinition ownerMod)
        {
            ownerMod = null;
            if (string.IsNullOrWhiteSpace(name)) return null;
            string clean = FortranIdentifierHelper.UnescapeIdentifier(name.Trim());
            string canonical = ResolveAlias(clean);
            VariableInfo info;
            if (LocalVars.TryGetValue(clean, out info)) return info;
            if (LocalVars.TryGetValue(canonical, out info)) return info;
            if (ModuleVars.TryGetValue(clean, out info))
            {
                VisibleVarOwners.TryGetValue(clean, out ownerMod);
                return info;
            }
            if (ModuleVars.TryGetValue(canonical, out info))
            {
                VisibleVarOwners.TryGetValue(canonical, out ownerMod);
                return info;
            }
            if (CommonVars.TryGetValue(clean, out info)) return info;
            if (CommonVars.TryGetValue(canonical, out info)) return info;
            if (ParentContext != null) return ParentContext.ResolveVar(clean, out ownerMod);
            return null;
        }

        public DerivedTypeInfo ResolveType(string name)
        {
            return ResolveType(name, out _);
        }

        public DerivedTypeInfo ResolveType(string name, out ModuleDefinition ownerMod)
        {
            ownerMod = null;
            if (string.IsNullOrWhiteSpace(name)) return null;
            string clean = FortranIdentifierHelper.UnescapeIdentifier(name.Trim());
            string canonical = ResolveAlias(clean);
            DerivedTypeInfo info;
            if (Types.TryGetValue(clean, out info))
            {
                VisibleTypeOwners.TryGetValue(clean, out ownerMod);
                return info;
            }
            if (Types.TryGetValue(canonical, out info))
            {
                VisibleTypeOwners.TryGetValue(canonical, out ownerMod);
                return info;
            }
            if (ParentContext != null) return ParentContext.ResolveType(clean, out ownerMod);
            return null;
        }

        public SubroutineSignature ResolveSubroutine(string name)
        {
            return ResolveSubroutine(name, out _);
        }

        public SubroutineSignature ResolveSubroutine(string name, out ModuleDefinition ownerMod)
        {
            ownerMod = null;
            if (string.IsNullOrWhiteSpace(name)) return null;
            string clean = FortranIdentifierHelper.UnescapeIdentifier(name.Trim());
            string canonical = ResolveAlias(clean);
            SubroutineSignature sig;
            if (VisibleSubroutines.TryGetValue(clean, out sig))
            {
                VisibleSubroutineOwners.TryGetValue(clean, out ownerMod);
                return sig;
            }
            if (VisibleSubroutines.TryGetValue(canonical, out sig))
            {
                VisibleSubroutineOwners.TryGetValue(canonical, out ownerMod);
                return sig;
            }
            if (ParentContext != null) return ParentContext.ResolveSubroutine(clean, out ownerMod);
            return null;
        }

        public List<string> ResolveGenericInterface(string name, out ModuleDefinition ownerMod)
        {
            ownerMod = null;
            if (string.IsNullOrWhiteSpace(name)) return null;
            string clean = FortranIdentifierHelper.UnescapeIdentifier(name.Trim());
            string canonical = ResolveAlias(clean);
            List<string> procs;
            if (GenericInterfaces.TryGetValue(clean, out procs))
            {
                VisibleGenericOwners.TryGetValue(clean, out ownerMod);
                return procs;
            }
            if (GenericInterfaces.TryGetValue(canonical, out procs))
            {
                VisibleGenericOwners.TryGetValue(canonical, out ownerMod);
                return procs;
            }
            if (ParentContext != null) return ParentContext.ResolveGenericInterface(clean, out ownerMod);
            return null;
        }

        public SubroutineSignature ResolveAbstractInterface(string name)
        {
            return ResolveAbstractInterface(name, out _);
        }

        public SubroutineSignature ResolveAbstractInterface(string name, out ModuleDefinition ownerMod)
        {
            ownerMod = null;
            if (string.IsNullOrWhiteSpace(name)) return null;
            string clean = FortranIdentifierHelper.UnescapeIdentifier(name.Trim());
            SubroutineSignature sig;
            if (AbstractInterfaces.TryGetValue(clean, out sig))
            {
                VisibleAbstractInterfaceOwners.TryGetValue(clean, out ownerMod);
                return sig;
            }
            if (ParentContext != null) return ParentContext.ResolveAbstractInterface(clean, out ownerMod);
            return null;
        }

        public string ResolveCanonicalIdentifier(string ident)
        {
            if (string.IsNullOrWhiteSpace(ident)) return ident;
            string clean = FortranIdentifierHelper.UnescapeIdentifier(ident.Trim());
            if (!string.IsNullOrEmpty(FunctionResultFortranName) &&
                !string.IsNullOrEmpty(FunctionResultCSharpName) &&
                string.Equals(clean, FunctionResultFortranName, StringComparison.OrdinalIgnoreCase))
            {
                return FunctionResultCSharpName;
            }
            VariableInfo v = ResolveVar(clean);
            if (v != null)
            {
                if (v.IsCommon && !string.IsNullOrEmpty(v.CommonClassName))
                    return v.CommonClassName + "." + v.Name;
                return v.Name;
            }
            SubroutineSignature s = ResolveSubroutine(clean);
            if (s != null) return s.Name;
            DerivedTypeInfo t = ResolveType(clean);
            if (t != null) return t.Name;
            string imported;
            if (ImportedCanonicalNames.TryGetValue(clean, out imported))
                return FortranIdentifierHelper.SanitizeIdentifier(imported);
            if (ParentContext != null) return ParentContext.ResolveCanonicalIdentifier(ident);
            return FortranIdentifierHelper.SanitizeIdentifier(ResolveAlias(clean));
        }

        public VariableInfo ResolveFieldInfo(DerivedTypeInfo ownerType, string fieldIdent)
        {
            if (ownerType == null || string.IsNullOrWhiteSpace(fieldIdent)) return null;
            string clean = FortranIdentifierHelper.UnescapeIdentifier(fieldIdent.Trim());
            DerivedTypeInfo cur = ownerType;
            int guard = 0;
            while (cur != null && guard++ < 16)
            {
                VariableInfo f = cur.Fields.FirstOrDefault(x =>
                    string.Equals(x.RawName ?? x.Name, clean, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(x.Name, clean, StringComparison.OrdinalIgnoreCase));
                if (f != null) return f;
                if (string.IsNullOrEmpty(cur.BaseTypeName)) break;
                cur = ResolveType(cur.BaseTypeName);
            }
            return null;
        }

        public string ResolveCanonicalFieldName(DerivedTypeInfo ownerType, string fieldIdent)
        {
            VariableInfo f = ResolveFieldInfo(ownerType, fieldIdent);
            if (f != null) return f.Name;
            return FortranIdentifierHelper.SanitizeIdentifier(fieldIdent);
        }

        public string ResolveImplicitCSharpType(string varName, bool mapRealToFloat)
        {
            if (!string.IsNullOrWhiteSpace(varName))
            {
                char first = char.ToUpperInvariant(FortranIdentifierHelper.UnescapeIdentifier(varName.Trim())[0]);
                for (int i = ImplicitRules.Count - 1; i >= 0; i--)
                {
                    var r = ImplicitRules[i];
                    if (first >= r.StartChar && first <= r.EndChar) return r.CSharpType;
                }
                if (ImplicitRules.Count == 0 && ParentContext != null)
                    return ParentContext.ResolveImplicitCSharpType(varName, mapRealToFloat);
                if (first >= 'I' && first <= 'N') return "int";
            }
            return mapRealToFloat ? "float" : "double";
        }

        public string ResolveExpressionElementType(string rawTarget)
        {
            if (string.IsNullOrWhiteSpace(rawTarget)) return "double";
            string trimmed = rawTarget.Trim();
            if (trimmed.IndexOf('%') >= 0 || trimmed.IndexOf('.') >= 0)
            {
                string[] parts = SplitTopLevelPercent(trimmed);
                if (parts.Length > 0)
                {
                    Match m0 = Regex.Match(parts[0].Trim(), @"^([A-Za-z_][A-Za-z0-9_$]*)");
                    if (m0.Success)
                    {
                        VariableInfo curVar = ResolveVar(m0.Groups[1].Value);
                        for (int k = 1; k < parts.Length && curVar != null && curVar.IsDerivedType; k++)
                        {
                            DerivedTypeInfo ti = ResolveType(curVar.CSharpType);
                            Match mk = Regex.Match(parts[k].Trim(), @"^([A-Za-z_][A-Za-z0-9_$]*)");
                            if (!mk.Success || ti == null) { curVar = null; break; }
                            curVar = ResolveFieldInfo(ti, mk.Groups[1].Value);
                        }
                        if (curVar != null) return curVar.CSharpType;
                    }
                }
            }
            Match id = Regex.Match(trimmed, @"^([A-Za-z_][A-Za-z0-9_$]*)");
            if (id.Success)
            {
                VariableInfo v = ResolveVar(id.Groups[1].Value);
                if (v != null) return v.CSharpType;
            }
            return "double";
        }

        private static string[] SplitTopLevelPercent(string s)
        {
            var list = new List<string>();
            int p = 0, b = 0, start = 0;
            bool inS = false, inD = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\'' && !inD) inS = !inS;
                else if (c == '"' && !inS) inD = !inD;
                else if (!inS && !inD)
                {
                    if (c == '(') p++;
                    else if (c == ')') p = Math.Max(0, p - 1);
                    else if (c == '[') b++;
                    else if (c == ']') b = Math.Max(0, b - 1);
                    else if ((c == '%' || (c == '.' && i + 1 < s.Length && (char.IsLetter(s[i + 1]) || s[i + 1] == '_' || s[i + 1] == '$'))) && p == 0 && b == 0)
                    {
                        list.Add(s.Substring(start, i - start));
                        start = i + 1;
                    }
                }
            }
            list.Add(s.Substring(start));
            return list.ToArray();
        }
    }
}
