using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FortranToCSharp
{
    internal enum ExprTokenKind
    {
        Eof,
        Identifier,
        Number,
        String,
        Bool,
        Operator,
        LParen,
        RParen,
        LBracket,
        RBracket,
        LArraySlash, // (/
        RArraySlash, // /)
        Comma,
        Colon,
        DoubleColon,
        Percent,
        Assign,
        Arrow
    }

    internal sealed class ExprToken
    {
        public ExprTokenKind Kind { get; set; }
        public string Text { get; set; }
        public string RawText { get; set; }
        public string SourceText { get; set; }
        public bool IsFloatLiteral { get; set; }
        public bool IsIntLiteral { get; set; }
        public bool IsCustomOp { get; set; }
    }

    internal sealed class ExprResult
    {
        public string Code { get; set; }
        public string ElementType { get; set; }
        public int Rank { get; set; }
        public bool IsDerivedType { get; set; }
        public bool IsLValue { get; set; }
        public bool IsReadOnlyLValue { get; set; }
        public bool IsIntLiteral { get; set; }
        public bool IsFloatLiteral { get; set; }
        public bool IsStringLiteral { get; set; }
        public bool IsBoolLiteral { get; set; }
        public string RawStringValue { get; set; }
        public VariableInfo ResolvedVar { get; set; }
        public string ArrayBaseCode { get; set; }
        public List<string> ArrayElementIndices { get; set; }
        public string ArrayMemberBase { get; set; }
        public string ArrayMemberField { get; set; }
        public int ArrayMemberRank { get; set; }
        public int ArrayMemberCharLen { get; set; }
        public bool IsArrayMemberProjection { get { return !string.IsNullOrEmpty(ArrayMemberBase); } }
        public bool IsArrayElement { get { return !string.IsNullOrEmpty(ArrayBaseCode) && ArrayElementIndices != null && ArrayElementIndices.Count > 0; } }
        public bool IsArray { get { return Rank > 0; } }
    }

    internal sealed class FortranExpressionParser
    {
        private readonly Func<string> _allocTempName;
        private readonly Action _markRuntimeUsed;
        private readonly Action _markFileIoUsed;
        private readonly bool _mapRealToFloat;
        private readonly bool _rewriteInteropPointers;
        private readonly Func<string, SymbolContext, int, bool?, SubroutineSignature> _resolveSubroutineGlobal;
        private readonly Func<SymbolContext, ModuleDefinition, string, string> _qualifyModuleMember;
        private readonly Func<string, List<ExprResult>, List<string>, SymbolContext, SubroutineSignature> _resolveGenericOverload;
        private readonly Func<SymbolContext, string, bool, int, string> _qualifyTypeForEmit;
        private readonly Func<string, SymbolContext, string> _resolveExternalConst;

        public FortranExpressionParser(
            Func<string> allocTempName,
            Action markRuntimeUsed,
            Action markFileIoUsed,
            bool mapRealToFloat,
            bool rewriteInteropPointers,
            Func<string, SymbolContext, int, bool?, SubroutineSignature> resolveSubroutineGlobal,
            Func<SymbolContext, ModuleDefinition, string, string> qualifyModuleMember = null,
            Func<string, List<ExprResult>, List<string>, SymbolContext, SubroutineSignature> resolveGenericOverload = null,
            Func<SymbolContext, string, bool, int, string> qualifyTypeForEmit = null,
            Func<string, SymbolContext, string> resolveExternalConst = null)
        {
            _allocTempName = allocTempName;
            _markRuntimeUsed = markRuntimeUsed;
            _markFileIoUsed = markFileIoUsed;
            _mapRealToFloat = mapRealToFloat;
            _rewriteInteropPointers = rewriteInteropPointers;
            _resolveSubroutineGlobal = resolveSubroutineGlobal;
            _qualifyModuleMember = qualifyModuleMember;
            _resolveGenericOverload = resolveGenericOverload;
            _qualifyTypeForEmit = qualifyTypeForEmit;
            _resolveExternalConst = resolveExternalConst;
        }

        private string QualifyType(SymbolContext ctx, string elemType, bool isArray = false, int rank = 0)
        {
            if (_qualifyTypeForEmit != null) return _qualifyTypeForEmit(ctx, elemType, isArray, rank);
            if (!isArray) return elemType;
            return rank <= 1 ? (elemType + "[]") : (elemType + "[" + new string(',', rank - 1) + "]");
        }

        public ExprResult ParseExpression(
            string expr,
            SymbolContext context,
            string expectedElementType = null,
            List<string> preambleStatements = null,
            bool allowInlineLambdaForRef = true)
        {
            if (string.IsNullOrWhiteSpace(expr))
            {
                return new ExprResult { Code = string.Empty, ElementType = expectedElementType ?? "double" };
            }

            List<ExprToken> tokens = Tokenize(expr, context);
            var parser = new ParserState(this, tokens, context, expectedElementType, preambleStatements, allowInlineLambdaForRef);
            ExprResult res = parser.ParseTop();
            if (parser.HasRemainingTokens)
            {
                // Fallback: append remaining tokens safely if expression was partially unexpected
                var extra = new StringBuilder(res.Code);
                while (!parser.IsAtEnd)
                {
                    ExprToken t = parser.Advance();
                    extra.Append(' ').Append(t.Text);
                }
                res.Code = extra.ToString().Trim();
            }
            return res;
        }

        public string ConvertExpression(
            string expr,
            SymbolContext context,
            string expectedElementType = null,
            List<string> preambleStatements = null)
        {
            return ParseExpression(expr, context, expectedElementType, preambleStatements, true).Code;
        }

        public bool TryParseSliceAssignment(string rawLhs, string rawRhs, SymbolContext context, List<string> preambleStatements, out string statement)
        {
            statement = null;
            if (string.IsNullOrWhiteSpace(rawLhs)) return false;

            string lhsTrim = rawLhs.Trim();
            int lastOpen = FindTrailingParenGroupStart(lhsTrim);
            if (lastOpen <= 0) return false;

            string baseExprText = lhsTrim.Substring(0, lastOpen).Trim();
            string innerText = lhsTrim.Substring(lastOpen + 1, lhsTrim.Length - lastOpen - 2).Trim();
            if (string.IsNullOrEmpty(baseExprText)) return false;

            List<string> rawArgs = SplitTopLevel(innerText, ',').Select(s => s.Trim()).ToList();
            if (rawArgs.Count == 0) return false;

            // Check if baseExprText resolves to a target VariableInfo (could be scalar, array, or derived-type field)
            ExprResult baseRes = ParseExpression(baseExprText, context, null, preambleStatements, false);

            // Case 1: String substring assignment: target(start:end) = rhs, including desc_Plane(i)(1:4), flsp%name(1:lx), TEXT(23:)
            if (baseRes.ElementType == "string" && !baseRes.IsArray && rawArgs.Count == 1 && HasTopLevelColon(rawArgs[0]))
            {
                _markRuntimeUsed();
                List<string> sp = SplitTopLevel(rawArgs[0], ':');
                string sRaw = sp.Count >= 1 ? sp[0].Trim() : string.Empty;
                string eRaw = sp.Count >= 2 ? sp[1].Trim() : string.Empty;
                string s1 = string.IsNullOrEmpty(sRaw) ? "1" : ConvertIntIndex(sRaw, context, preambleStatements);
                string e1 = string.IsNullOrEmpty(eRaw) ? "-1" : ConvertIntIndex(eRaw, context, preambleStatements);
                string rhsCode = ConvertExpression(rawRhs, context, "string", preambleStatements);
                string lenExpr = GetFixedLengthExpression(context, baseRes.ResolvedVar, baseRes.Code, preambleStatements);
                string lenArg = !string.IsNullOrEmpty(lenExpr) ? (", " + lenExpr) : string.Empty;
                statement = baseRes.Code + " = SetSubstring(" + baseRes.Code + ", " + s1 + ", " + e1 + ", " + rhsCode + lenArg + ");";
                return true;
            }

            // Case 2: Vector subscript assignment: arr(idx_arr) = rhs
            if (baseRes.IsArray && rawArgs.Count == 1 && !HasTopLevelColon(rawArgs[0]))
            {
                ExprResult idx0 = ParseExpression(rawArgs[0], context, "int", preambleStatements, false);
                if (idx0.Rank == 1)
                {
                    ExprResult rhsRes = ParseExpression(rawRhs, context, baseRes.ElementType, preambleStatements, false);
                    string rhsExpr = CoerceSliceRhs(rhsRes, baseRes.ElementType, rhsRes.Rank, preambleStatements);
                    _markRuntimeUsed();
                    statement = "SetIndexedSlice1D(" + baseRes.Code + ", " + idx0.Code + ", " + rhsExpr + ");";
                    return true;
                }
            }

            // Case 2b: Array slice assignment: arr(1:n) = ..., obj%arr(1, :) = ..., arr(:, :, k) = ...
            if (baseRes.IsArray && rawArgs.Any(HasTopLevelColon))
            {
                VariableInfo varInfo = baseRes.ResolvedVar;
                ExprResult rhsRes = ParseExpression(rawRhs, context, baseRes.ElementType, preambleStatements, false);
                string rhsExpr = CoerceSliceRhs(rhsRes, baseRes.ElementType, rhsRes.Rank, preambleStatements);
                _markRuntimeUsed();

                if (rawArgs.Count == 1)
                {
                    SliceBounds b0 = ParseSliceBounds(rawArgs[0], baseRes.Code, varInfo, 0, true, context, preambleStatements);
                    statement = "SetSlice1D(" + baseRes.Code + ", " + b0.StartZeroBased + ", " + b0.EndZeroBased + ", " + rhsExpr + (b0.Step == "1" ? "" : ", " + b0.Step) + ");";
                    return true;
                }
                if (rawArgs.Count == 2)
                {
                    bool d0 = HasTopLevelColon(rawArgs[0]), d1 = HasTopLevelColon(rawArgs[1]);
                    if (!d0 && d1)
                    {
                        string r0 = AdjustIndexToZeroBased(ConvertIntIndex(rawArgs[0], context, preambleStatements), GetDimensionLowerBound(varInfo, 0, context));
                        SliceBounds cb = ParseSliceBounds(rawArgs[1], baseRes.Code, varInfo, 1, false, context, preambleStatements);
                        statement = "SetSliceRow(" + baseRes.Code + ", " + r0 + ", " + cb.StartZeroBased + ", " + cb.EndZeroBased + ", " + rhsExpr + (cb.Step == "1" ? "" : ", " + cb.Step) + ");";
                        return true;
                    }
                    if (d0 && !d1)
                    {
                        SliceBounds rb = ParseSliceBounds(rawArgs[0], baseRes.Code, varInfo, 0, false, context, preambleStatements);
                        string c0 = AdjustIndexToZeroBased(ConvertIntIndex(rawArgs[1], context, preambleStatements), GetDimensionLowerBound(varInfo, 1, context));
                        statement = "SetSliceCol(" + baseRes.Code + ", " + rb.StartZeroBased + ", " + rb.EndZeroBased + ", " + c0 + ", " + rhsExpr + (rb.Step == "1" ? "" : ", " + rb.Step) + ");";
                        return true;
                    }
                    if (d0 && d1)
                    {
                        SliceBounds rb = ParseSliceBounds(rawArgs[0], baseRes.Code, varInfo, 0, false, context, preambleStatements);
                        SliceBounds cb = ParseSliceBounds(rawArgs[1], baseRes.Code, varInfo, 1, false, context, preambleStatements);
                        string st = (rb.Step == "1" && cb.Step == "1") ? "" : (", " + rb.Step + ", " + cb.Step);
                        statement = "SetSlice2D(" + baseRes.Code + ", " + rb.StartZeroBased + ", " + rb.EndZeroBased + ", " + cb.StartZeroBased + ", " + cb.EndZeroBased + ", " + rhsExpr + st + ");";
                        return true;
                    }
                }
                if (rawArgs.Count >= 3 && rawArgs.Count <= 5)
                {
                    // General 3D/4D/5D slice setter via SetSliceND
                    statement = BuildNDSliceAssignment(baseRes.Code, varInfo, rawArgs, rhsExpr, context, preambleStatements);
                    return true;
                }
            }

            return false;
        }

        public bool TryParseStringWriteTarget(
            string rawUnit,
            SymbolContext context,
            List<string> preambleStatements,
            out string targetCSharpExpr,
            out string start1Expr,
            out string end1Expr,
            out string fixedLengthExpr,
            out bool isSubstringSlice)
        {
            targetCSharpExpr = null;
            start1Expr = null;
            end1Expr = null;
            fixedLengthExpr = null;
            isSubstringSlice = false;

            string trimmed = (rawUnit ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed)) return false;

            int lastOpen = FindTrailingParenGroupStart(trimmed);
            if (lastOpen > 0)
            {
                string basePart = trimmed.Substring(0, lastOpen).Trim();
                string inner = trimmed.Substring(lastOpen + 1, trimmed.Length - lastOpen - 2).Trim();
                List<string> args = SplitTopLevel(inner, ',').Select(a => a.Trim()).ToList();

                ExprResult baseRes = ParseExpression(basePart, context, null, preambleStatements, false);
                if (baseRes.ElementType == "string" && !baseRes.IsArray && args.Count == 1 && HasTopLevelColon(args[0]))
                {
                    List<string> sp = SplitTopLevel(args[0], ':');
                    string sRaw = sp.Count >= 1 ? sp[0].Trim() : string.Empty;
                    string eRaw = sp.Count >= 2 ? sp[1].Trim() : string.Empty;
                    targetCSharpExpr = baseRes.Code;
                    start1Expr = string.IsNullOrEmpty(sRaw) ? "1" : ConvertIntIndex(sRaw, context, preambleStatements);
                    end1Expr = string.IsNullOrEmpty(eRaw) ? "-1" : ConvertIntIndex(eRaw, context, preambleStatements);
                    fixedLengthExpr = GetFixedLengthExpression(context, baseRes.ResolvedVar, baseRes.Code, preambleStatements);
                    isSubstringSlice = true;
                    return true;
                }
            }

            ExprResult fullRes = ParseExpression(trimmed, context, null, preambleStatements, false);
            if (fullRes.ElementType == "string" && !fullRes.IsArray && fullRes.IsLValue)
            {
                targetCSharpExpr = fullRes.Code;
                fixedLengthExpr = GetFixedLengthExpression(context, fullRes.ResolvedVar, fullRes.Code, preambleStatements);
                isSubstringSlice = false;
                return true;
            }

            return false;
        }

        public bool TryParseAllocateSpec(
            string spec,
            SymbolContext context,
            List<string> preambleStatements,
            out string targetCSharpExpr,
            out VariableInfo targetVar,
            out List<ArrayDimension> dims)
        {
            targetCSharpExpr = null;
            targetVar = null;
            dims = null;

            string trimmed = (spec ?? string.Empty).Trim();
            int lastOpen = FindTrailingParenGroupStart(trimmed);
            if (lastOpen <= 0) return false;

            string targetPart = trimmed.Substring(0, lastOpen).Trim();
            string dimPart = trimmed.Substring(lastOpen + 1, trimmed.Length - lastOpen - 2).Trim();
            if (string.IsNullOrEmpty(targetPart) || string.IsNullOrEmpty(dimPart)) return false;

            dims = ParseArrayDimensions(dimPart);
            ExprResult targetRes = ParseExpression(targetPart, context, null, preambleStatements, false);
            targetCSharpExpr = targetRes.Code;
            targetVar = targetRes.ResolvedVar;

            if (targetVar == null)
            {
                targetVar = new VariableInfo
                {
                    Name = targetRes.Code,
                    RawName = targetPart,
                    CSharpType = string.IsNullOrEmpty(targetRes.ElementType) ? (_mapRealToFloat ? "float" : "double") : targetRes.ElementType,
                    IsDerivedType = targetRes.IsDerivedType,
                    IsArray = true,
                    IsAllocatable = true,
                    Dimensions = dims
                };
            }
            else
            {
                targetVar.IsArray = true;
                targetVar.Dimensions = dims;
            }
            return true;
        }

        public string CoerceScalarForAssignment(ExprResult rhs, string targetElementType)
        {
            if (rhs == null) return string.Empty;
            string code = rhs.Code;
            if (string.IsNullOrEmpty(targetElementType) || rhs.IsArray) return code;

            if (targetElementType == "int")
            {
                if (rhs.IsStringLiteral && rhs.RawStringValue != null)
                {
                    _markRuntimeUsed();
                    return "FortranCharToInt(" + code + ")";
                }
                if (rhs.ElementType == "string")
                {
                    _markRuntimeUsed();
                    return "FortranCharToInt(" + code + ")";
                }
                if (rhs.IsBoolLiteral) return code == "true" ? "1" : "0";
                if (rhs.ElementType == "bool") return "(" + EnsureBooleanCSharp(code, rhs) + ") ? 1 : 0";
                if (rhs.IsIntLiteral) return code;
                if (Regex.IsMatch(code, @"^[+-]?\d+\.0+$")) return code.Substring(0, code.IndexOf('.'));
                if (rhs.ElementType != "int") return "(int)(" + code + ")";
                return code;
            }

            if (targetElementType == "float")
            {
                if (rhs.ElementType == "string") { _markRuntimeUsed(); return "FortranCharToFloat(" + code + ")"; }
                if (rhs.IsBoolLiteral) return code == "true" ? "1.0f" : "0.0f";
                if (rhs.ElementType == "bool") return "(" + EnsureBooleanCSharp(code, rhs) + " ? 1.0f : 0.0f)";
                if (rhs.IsIntLiteral || Regex.IsMatch(code, @"^[+-]?\d+$")) return code + ".0f";
                if (rhs.IsFloatLiteral || Regex.IsMatch(code, @"^[+-]?\d+(?:\.\d+)?(?:[Ee][+-]?\d+)?$")) return code + "f";
                if (rhs.ElementType != "float") return "(float)(" + code + ")";
                return code;
            }

            if (targetElementType == "double")
            {
                if (rhs.ElementType == "string") { _markRuntimeUsed(); return "FortranCharToDouble(" + code + ")"; }
                if (rhs.IsBoolLiteral) return code == "true" ? "1.0" : "0.0";
                if (rhs.ElementType == "bool") return "(" + EnsureBooleanCSharp(code, rhs) + " ? 1.0 : 0.0)";
                if (rhs.ElementType == "int" && rhs.IsIntLiteral) return code + ".0";
                return code;
            }

            if (targetElementType == "bool")
            {
                return EnsureBooleanCSharp(code, rhs);
            }

            if (targetElementType == "string" && rhs.ElementType != "string" && code != "null")
            {
                return "Convert.ToString(" + code + ", System.Globalization.CultureInfo.InvariantCulture)";
            }

            return code;
        }

        private string CoerceSliceRhs(ExprResult rhs, string targetElemType, int rank, List<string> preamble)
        {
            if (rhs == null) return "default(" + targetElemType + ")";
            if (!rhs.IsArray)
            {
                string c = CoerceScalarForAssignment(rhs, targetElemType);
                if (!string.Equals(rhs.ElementType, targetElemType, StringComparison.OrdinalIgnoreCase))
                {
                    if (targetElemType == "double" && (rhs.ElementType == "int" || rhs.ElementType == "float" || rhs.ElementType == "bool"))
                        return rhs.ElementType == "bool" ? ("(" + c + " ? 1.0 : 0.0)") : (rhs.IsIntLiteral ? (rhs.Code.EndsWith(".0") ? rhs.Code : rhs.Code + ".0") : ("Convert.ToDouble(" + c + ")"));
                    if (targetElemType == "float" && (rhs.ElementType == "int" || rhs.ElementType == "double"))
                        return "(float)(" + c + ")";
                    if (targetElemType == "int" && (rhs.ElementType == "double" || rhs.ElementType == "float"))
                        return "(int)(" + c + ")";
                }
                return c;
            }
            if (!string.Equals(rhs.ElementType, targetElemType, StringComparison.OrdinalIgnoreCase) && rhs.Rank == 1)
            {
                if (targetElemType == "double") return "Array.ConvertAll(" + rhs.Code + ", _cv => Convert.ToDouble(_cv))";
                if (targetElemType == "float") return "Array.ConvertAll(" + rhs.Code + ", _cv => (float)(_cv))";
                if (targetElemType == "int") return "Array.ConvertAll(" + rhs.Code + ", _cv => (int)(_cv))";
            }
            return rhs.Code;
        }

        public string EnsureBooleanCSharp(string csharpExpr, ExprResult exprInfo = null)
        {
            string t = (csharpExpr ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(t)) return "false";
            if (exprInfo != null)
            {
                if (exprInfo.ElementType == "bool" && !exprInfo.IsArray) return t;
                if (exprInfo.ElementType == "int" && !exprInfo.IsArray) return "(" + t + " != 0)";
                if ((exprInfo.ElementType == "double" || exprInfo.ElementType == "float") && !exprInfo.IsArray)
                    return "(" + t + " != 0)";
            }
            return t;
        }

        public string GetFixedLengthExpression(SymbolContext context, VariableInfo v, string targetExpr, List<string> preamble = null)
        {
            if (v == null || v.CSharpType != "string") return null;
            if (v.CharLength > 0) return v.CharLength.ToString();
            if (v.IsAssumedCharLength) return "string.IsNullOrEmpty(" + targetExpr + ") ? 0 : (" + targetExpr + ").Length";
            if (!string.IsNullOrEmpty(v.CharLengthExpr))
            {
                string trimmed = v.CharLengthExpr.Trim();
                if (trimmed == "*" || trimmed == ":") return "string.IsNullOrEmpty(" + targetExpr + ") ? 0 : (" + targetExpr + ").Length";
                if (Regex.IsMatch(trimmed, @"^[A-Za-z_][A-Za-z0-9_$]*$") && context != null && context.ResolveVar(trimmed) == null)
                {
                    string extConst = _resolveExternalConst != null ? _resolveExternalConst(trimmed, context) : null;
                    if (!string.IsNullOrEmpty(extConst)) return extConst;
                    return "string.IsNullOrEmpty(" + targetExpr + ") ? 0 : (" + targetExpr + ").Length";
                }
                return ConvertExpression(trimmed, context, "int", preamble);
            }

            return null;
        }

        public static List<ArrayDimension> ParseArrayDimensions(string rawDims)
        {
            var list = new List<ArrayDimension>();
            foreach (string part in SplitTopLevel(rawDims, ','))
            {
                string trimmed = part.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;
                int colonIdx = IndexOfTopLevelChar(trimmed, ':');
                if (colonIdx >= 0)
                {
                    string lower = trimmed.Substring(0, colonIdx).Trim();
                    string upper = trimmed.Substring(colonIdx + 1).Trim();
                    list.Add(new ArrayDimension
                    {
                        LowerBound = string.IsNullOrEmpty(lower) ? "1" : lower,
                        UpperBound = upper
                    });
                }
                else
                {
                    list.Add(new ArrayDimension { LowerBound = "1", UpperBound = trimmed });
                }
            }
            return list;
        }

        public static List<string> SplitTopLevel(string input, char delimiter)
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
                    else if (c == delimiter && pDepth == 0 && bDepth == 0)
                    {
                        result.Add(input.Substring(start, i - start));
                        start = i + 1;
                    }
                }
            }
            result.Add(input.Substring(start));
            return result;
        }

        public static int FindMatchingParen(string text, int openIndex)
        {
            if (string.IsNullOrEmpty(text) || openIndex < 0 || openIndex >= text.Length || text[openIndex] != '(') return -1;
            int depth = 0;
            bool inSingle = false, inDouble = false;
            for (int i = openIndex; i < text.Length; i++)
            {
                char c = text[i];
                if (inSingle)
                {
                    if (c == '\'') { if (i + 1 < text.Length && text[i + 1] == '\'') { i++; continue; } inSingle = false; }
                }
                else if (inDouble)
                {
                    if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { i++; continue; } inDouble = false; }
                }
                else
                {
                    if (c == '\'') inSingle = true;
                    else if (c == '"') inDouble = true;
                    else if (c == '(') depth++;
                    else if (c == ')') { depth--; if (depth == 0) return i; }
                }
            }
            return -1;
        }

        private static int FindTrailingParenGroupStart(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.EndsWith(")")) return -1;
            int depth = 0;
            bool inSingle = false, inDouble = false;
            for (int i = text.Length - 1; i >= 0; i--)
            {
                char c = text[i];
                if (inSingle)
                {
                    if (c == '\'') { if (i - 1 >= 0 && text[i - 1] == '\'') { i--; continue; } inSingle = false; }
                }
                else if (inDouble)
                {
                    if (c == '"') { if (i - 1 >= 0 && text[i - 1] == '"') { i--; continue; } inDouble = false; }
                }
                else
                {
                    if (c == '\'') inSingle = true;
                    else if (c == '"') inDouble = true;
                    else if (c == ')') depth++;
                    else if (c == '(') { depth--; if (depth == 0) return i; }
                }
            }
            return -1;
        }

        private static int IndexOfTopLevelChar(string s, char ch)
        {
            int p = 0, b = 0;
            bool inS = false, inD = false;
            for (int i = 0; i < s.Length; i++)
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
                    else if (c == ch && p == 0 && b == 0) return i;
                }
            }
            return -1;
        }

        public static bool HasTopLevelColon(string expr)
        {
            return IndexOfTopLevelChar(expr, ':') >= 0;
        }

        public static int FindAssignmentEquals(string s)
        {
            int pDepth = 0, bDepth = 0;
            bool inSingle = false, inDouble = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inSingle) { if (c == '\'') { if (i + 1 < s.Length && s[i + 1] == '\'') { i++; continue; } inSingle = false; } }
                else if (inDouble) { if (c == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { i++; continue; } inDouble = false; } }
                else
                {
                    if (c == '\'') inSingle = true;
                    else if (c == '"') inDouble = true;
                    else if (c == '(') pDepth++;
                    else if (c == ')') pDepth = Math.Max(0, pDepth - 1);
                    else if (c == '[') bDepth++;
                    else if (c == ']') bDepth = Math.Max(0, bDepth - 1);
                    else if (c == '=' && pDepth == 0 && bDepth == 0)
                    {
                        char prev = i > 0 ? s[i - 1] : '\0';
                        char next = i + 1 < s.Length ? s[i + 1] : '\0';
                        if (prev != '=' && prev != '/' && prev != '<' && prev != '>' && next != '=' && next != '>')
                            return i;
                    }
                }
            }
            return -1;
        }

        public string AdjustIndexToZeroBased(string indexExpr, string lowerBoundExpr)
        {
            if (lowerBoundExpr == "0") return indexExpr;
            int idxInt, lowerInt;
            if (int.TryParse(indexExpr, out idxInt) && int.TryParse(lowerBoundExpr, out lowerInt))
                return (idxInt - lowerInt).ToString();
            string left = Regex.IsMatch(indexExpr, @"^[\w\.\[\]@]+$") ? indexExpr : ("(" + indexExpr + ")");
            if (lowerBoundExpr == "1") return left + " - 1";
            string right = Regex.IsMatch(lowerBoundExpr, @"^[\w@]+$") ? lowerBoundExpr : ("(" + lowerBoundExpr + ")");
            return left + " - " + right;
        }

        private string GetDimensionLowerBound(VariableInfo v, int d, SymbolContext ctx)
        {
            if (v != null && v.Dimensions != null && d < v.Dimensions.Count && !string.IsNullOrWhiteSpace(v.Dimensions[d].LowerBound))
                return ConvertExpression(v.Dimensions[d].LowerBound, ctx, "int");
            return "1";
        }

        private string GetDimensionUpperBound(VariableInfo v, int d, SymbolContext ctx)
        {
            if (v != null && v.Dimensions != null && d < v.Dimensions.Count && !string.IsNullOrWhiteSpace(v.Dimensions[d].UpperBound))
                return ConvertExpression(v.Dimensions[d].UpperBound, ctx, "int");
            return string.Empty;
        }

        private static string CoerceIndexResult(ExprResult idxRes)
        {
            if (idxRes == null) return "0";
            if (idxRes.IsArray && idxRes.Rank == 1 && idxRes.ElementType == "int") return idxRes.Code + "[0]";
            if (idxRes.ElementType == "bool") return "((" + idxRes.Code + ") ? -1 : 0)";
            if (idxRes.ElementType == "double" || idxRes.ElementType == "float") return "(int)(" + idxRes.Code + ")";
            return idxRes.Code;
        }

        private string ConvertIntIndex(string raw, SymbolContext context, List<string> preamble)
        {
            return CoerceIndexResult(ParseExpression(raw, context, "int", preamble, true));
        }

        private SliceBounds ParseSliceBounds(string rawSub, string targetCSharpExpr, VariableInfo varInfo, int dimIndex, bool is1D, SymbolContext context, List<string> preamble)
        {
            List<string> parts = SplitTopLevel(rawSub, ':');
            string sRaw = parts.Count >= 1 ? parts[0].Trim() : string.Empty;
            string eRaw = parts.Count >= 2 ? parts[1].Trim() : string.Empty;
            string stRaw = parts.Count >= 3 ? parts[2].Trim() : string.Empty;
            string lb = GetDimensionLowerBound(varInfo, dimIndex, context);

            string s0 = string.IsNullOrEmpty(sRaw) ? "0" : AdjustIndexToZeroBased(ConvertIntIndex(sRaw, context, preamble), lb);
            string e0;
            if (!string.IsNullOrEmpty(eRaw))
            {
                e0 = AdjustIndexToZeroBased(ConvertIntIndex(eRaw, context, preamble), lb);
            }
            else
            {
                string ub = GetDimensionUpperBound(varInfo, dimIndex, context);
                if (!string.IsNullOrEmpty(ub) && int.TryParse(ub, out _))
                    e0 = AdjustIndexToZeroBased(ub, lb);
                else
                    e0 = is1D ? (targetCSharpExpr + ".Length - 1") : (targetCSharpExpr + ".GetLength(" + dimIndex + ") - 1");
            }
            string step = string.IsNullOrEmpty(stRaw) ? "1" : ConvertIntIndex(stRaw, context, preamble);
            return new SliceBounds { StartZeroBased = s0, EndZeroBased = e0, Step = step };
        }

        private string BuildNDSliceRead(string targetExpr, VariableInfo varInfo, List<string> rawSubscripts, SymbolContext context, List<string> preamble, out int outRank)
        {
            _markRuntimeUsed();
            var sliceDims = new List<int>();
            for (int d = 0; d < rawSubscripts.Count; d++)
            {
                if (HasTopLevelColon(rawSubscripts[d])) sliceDims.Add(d);
            }

            outRank = sliceDims.Count;
            var allBounds = new List<string> { targetExpr };
            for (int d = 0; d < rawSubscripts.Count; d++)
            {
                if (HasTopLevelColon(rawSubscripts[d]))
                {
                    SliceBounds b = ParseSliceBounds(rawSubscripts[d], targetExpr, varInfo, d, false, context, preamble);
                    allBounds.Add(b.StartZeroBased);
                    allBounds.Add(b.EndZeroBased);
                    allBounds.Add(b.Step);
                }
                else
                {
                    string idx0 = AdjustIndexToZeroBased(ConvertIntIndex(rawSubscripts[d], context, preamble), GetDimensionLowerBound(varInfo, d, context));
                    allBounds.Add(idx0);
                    allBounds.Add(idx0);
                    allBounds.Add("1");
                }
            }

            if (rawSubscripts.Count == 3)
            {
                if (outRank == 1) return "Slice3DTo1D(" + string.Join(", ", allBounds) + ")";
                if (outRank == 2) return "Slice3DTo2D(" + string.Join(", ", allBounds) + ")";
                return "Slice3D(" + string.Join(", ", allBounds) + ")";
            }
            if (rawSubscripts.Count == 4)
            {
                if (outRank == 1) return "Slice4DTo1D(" + string.Join(", ", allBounds) + ")";
                if (outRank == 2) return "Slice4DTo2D(" + string.Join(", ", allBounds) + ")";
                if (outRank == 3) return "Slice4DTo3D(" + string.Join(", ", allBounds) + ")";
                return "Slice4D(" + string.Join(", ", allBounds) + ")";
            }
            if (outRank == 1) return "Slice5DTo1D(" + string.Join(", ", allBounds) + ")";
            if (outRank == 2) return "Slice5DTo2D(" + string.Join(", ", allBounds) + ")";
            if (outRank == 3) return "Slice5DTo3D(" + string.Join(", ", allBounds) + ")";
            if (outRank == 4) return "Slice5DTo4D(" + string.Join(", ", allBounds) + ")";
            return "Slice5D(" + string.Join(", ", allBounds) + ")";
        }

        private string BuildNDSliceAssignment(string targetExpr, VariableInfo varInfo, List<string> rawSubscripts, string rhsExpr, SymbolContext context, List<string> preamble)
        {
            _markRuntimeUsed();
            var args = new List<string> { targetExpr };
            for (int d = 0; d < rawSubscripts.Count; d++)
            {
                if (HasTopLevelColon(rawSubscripts[d]))
                {
                    SliceBounds b = ParseSliceBounds(rawSubscripts[d], targetExpr, varInfo, d, false, context, preamble);
                    args.Add(b.StartZeroBased);
                    args.Add(b.EndZeroBased);
                    args.Add(b.Step);
                }
                else
                {
                    string idx0 = AdjustIndexToZeroBased(ConvertIntIndex(rawSubscripts[d], context, preamble), GetDimensionLowerBound(varInfo, d, context));
                    args.Add(idx0);
                    args.Add(idx0);
                    args.Add("1");
                }
            }
            args.Add(rhsExpr);
            string fn = rawSubscripts.Count == 3 ? "SetSlice3D(" : (rawSubscripts.Count == 4 ? "SetSlice4D(" : "SetSlice5D(");
            return fn + string.Join(", ", args) + ");";
        }

        private static List<ExprToken> Tokenize(string expr, SymbolContext context = null)
        {
            var tokens = new List<ExprToken>();
            int i = 0;
            int n = expr.Length;

            while (i < n)
            {
                char c = expr[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }

                // Prefix BOZ literal: Z'FF', X'FF', B'101', O'77'
                if ((c == 'Z' || c == 'z' || c == 'X' || c == 'x' || c == 'B' || c == 'b' || c == 'O' || c == 'o') &&
                    i + 1 < n && (expr[i + 1] == '\'' || expr[i + 1] == '"'))
                {
                    char baseCh = char.ToUpperInvariant(c);
                    char q = expr[i + 1];
                    int j = i + 2;
                    var rawBoz = new StringBuilder();
                    while (j < n && expr[j] != q) { rawBoz.Append(expr[j]); j++; }
                    if (j < n) j++;
                    string lit = rawBoz.ToString().Trim();
                    tokens.Add(new ExprToken { Kind = ExprTokenKind.Number, Text = ConvertBozToCSharpIntLiteral(lit, baseCh), RawText = expr.Substring(i, j - i), IsIntLiteral = true });
                    i = j;
                    continue;
                }

                // String literal (plus optional Intel trailing C / B / O / Z / X suffix)
                if (c == '\'' || c == '"')
                {
                    int strStart = i;
                    char quote = c;
                    i++;
                    var csb = new StringBuilder("\"");
                    var rawVal = new StringBuilder();
                    while (i < n)
                    {
                        if (expr[i] == quote)
                        {
                            if (i + 1 < n && expr[i + 1] == quote)
                            {
                                rawVal.Append(quote);
                                csb.Append(quote == '"' ? "\\\"" : "'");
                                i += 2;
                                continue;
                            }
                            i++;
                            break;
                        }
                        char sc = expr[i++];
                        rawVal.Append(sc);
                        if (sc == '\0') { csb.Append("\\0"); continue; }
                        if (sc == '\\' || sc == '"') csb.Append('\\');
                        else if (sc == '\n') { csb.Append("\\n"); continue; }
                        else if (sc == '\r') { csb.Append("\\r"); continue; }
                        else if (sc == '\t') { csb.Append("\\t"); continue; }
                        csb.Append(sc);
                    }
                    if (i < n && (i + 1 >= n || (!char.IsLetterOrDigit(expr[i + 1]) && expr[i + 1] != '_' && expr[i + 1] != '$')))
                    {
                        char sfx = char.ToUpperInvariant(expr[i]);
                        if (sfx == 'C')
                        {
                            i++;
                            rawVal.Append('\0');
                            csb.Append("\\0");
                        }
                        else if (sfx == 'B' || sfx == 'O' || sfx == 'Z' || sfx == 'X')
                        {
                            i++;
                            tokens.Add(new ExprToken { Kind = ExprTokenKind.Number, Text = ConvertBozToCSharpIntLiteral(rawVal.ToString().Trim(), sfx), RawText = rawVal.ToString(), SourceText = expr.Substring(strStart, i - strStart), IsIntLiteral = true });
                            continue;
                        }
                    }
                    csb.Append('"');
                    tokens.Add(new ExprToken { Kind = ExprTokenKind.String, Text = csb.ToString(), RawText = rawVal.ToString(), SourceText = expr.Substring(strStart, i - strStart) });
                    continue;
                }

                // Number literal: starts with digit or '.' followed by digit
                if (char.IsDigit(c) || (c == '.' && i + 1 < n && char.IsDigit(expr[i + 1])))
                {
                    int start = i;
                    bool hasDot = false;
                    bool hasExp = false;

                    while (i < n && char.IsDigit(expr[i])) i++;
                    if (i < n && expr[i] == '.')
                    {
                        // Do not consume '.' if followed by a Fortran dotted operator like .AND., .EQ., .OR.
                        if (!IsDottedOperatorAhead(expr, i))
                        {
                            hasDot = true;
                            i++;
                            while (i < n && char.IsDigit(expr[i])) i++;
                        }
                    }
                    if (i < n && (expr[i] == 'e' || expr[i] == 'E' || expr[i] == 'd' || expr[i] == 'D'))
                    {
                        int expPos = i + 1;
                        if (expPos < n && (expr[expPos] == '+' || expr[expPos] == '-')) expPos++;
                        if (expPos < n && char.IsDigit(expr[expPos]))
                        {
                            hasExp = true;
                            i = expPos;
                            while (i < n && char.IsDigit(expr[i])) i++;
                        }
                    }

                    string rawNum = expr.Substring(start, i - start);
                    // Strip kind suffix _dp, _8, _r8, etc.
                    if (i < n && expr[i] == '_')
                    {
                        i++;
                        while (i < n && (char.IsLetterOrDigit(expr[i]) || expr[i] == '_')) i++;
                    }

                    string norm = NormalizeNumericLiteral(rawNum, hasDot, hasExp);
                    tokens.Add(new ExprToken
                    {
                        Kind = ExprTokenKind.Number,
                        Text = norm,
                        RawText = rawNum,
                        IsIntLiteral = !hasDot && !hasExp,
                        IsFloatLiteral = hasDot || hasExp
                    });
                    continue;
                }

                // Dotted literals & built-in / custom operators OR DEC Fortran '.' member access
                if (c == '.')
                {
                    Match dm = Regex.Match(expr.Substring(i), @"^\.(TRUE|FALSE|AND|OR|NOT|EQV|NEQV|XOR|EQ|NE|LT|LE|GT|GE)\.", RegexOptions.IgnoreCase);
                    if (dm.Success)
                    {
                        string kw = dm.Groups[1].Value.ToUpperInvariant();
                        i += dm.Length;
                        if (kw == "TRUE") tokens.Add(new ExprToken { Kind = ExprTokenKind.Bool, Text = "true", RawText = dm.Value });
                        else if (kw == "FALSE") tokens.Add(new ExprToken { Kind = ExprTokenKind.Bool, Text = "false", RawText = dm.Value });
                        else tokens.Add(new ExprToken { Kind = ExprTokenKind.Operator, Text = "." + kw + ".", RawText = dm.Value });
                        continue;
                    }

                    Match customOp = Regex.Match(expr.Substring(i), @"^\.([A-Za-z_][A-Za-z0-9_]*)\.");
                    if (customOp.Success)
                    {
                        string opKey = "." + customOp.Groups[1].Value + ".";
                        bool isDeclaredCustom = (context != null && context.ResolveOperatorFunction(opKey) != null) || IsKnownCustomOperatorName(customOp.Groups[1].Value);
                        bool hasLeftBoundIdent = i > 0 && !char.IsWhiteSpace(expr[i - 1]) && expr[i - 1] != '(' && expr[i - 1] != '[' && expr[i - 1] != ',';
                        bool hasRightBoundIdent = i + customOp.Length < n && !char.IsWhiteSpace(expr[i + customOp.Length]) && expr[i + customOp.Length] != '(' && expr[i + customOp.Length] != ')';
                        if (isDeclaredCustom || !(hasLeftBoundIdent && hasRightBoundIdent))
                        {
                            i += customOp.Length;
                            tokens.Add(new ExprToken { Kind = ExprTokenKind.Operator, Text = opKey, RawText = customOp.Value, IsCustomOp = true });
                            continue;
                        }
                    }

                    // DEC Fortran dot member access: obj.field, arr(i).field
                    if (tokens.Count > 0)
                    {
                        var pk = tokens[tokens.Count - 1].Kind;
                        if (pk == ExprTokenKind.Identifier || pk == ExprTokenKind.RParen || pk == ExprTokenKind.RBracket)
                        {
                            int nextNonWs = i + 1;
                            while (nextNonWs < n && char.IsWhiteSpace(expr[nextNonWs])) nextNonWs++;
                            if (nextNonWs < n && (char.IsLetter(expr[nextNonWs]) || expr[nextNonWs] == '_' || expr[nextNonWs] == '$'))
                            {
                                tokens.Add(new ExprToken { Kind = ExprTokenKind.Percent, Text = "." });
                                i++;
                                continue;
                            }
                        }
                    }
                }

                // Identifier (includes $ anywhere as Intel Fortran extension, e.g. $MAXPATH, FILE$INFO)
                if (char.IsLetter(c) || c == '_' || c == '$')
                {
                    int start = i;
                    while (i < n && (char.IsLetterOrDigit(expr[i]) || expr[i] == '_' || expr[i] == '$')) i++;
                    string id = expr.Substring(start, i - start);
                    tokens.Add(new ExprToken { Kind = ExprTokenKind.Identifier, Text = id, RawText = id });
                    continue;
                }

                // Multi-char operators & delimiters
                if (i + 1 < n)
                {
                    string two = expr.Substring(i, 2);
                    if (two == "(/") { tokens.Add(new ExprToken { Kind = ExprTokenKind.LArraySlash, Text = "(/" }); i += 2; continue; }
                    if (two == "/)") { tokens.Add(new ExprToken { Kind = ExprTokenKind.RArraySlash, Text = "/)" }); i += 2; continue; }
                    if (two == "::") { tokens.Add(new ExprToken { Kind = ExprTokenKind.DoubleColon, Text = "::" }); i += 2; continue; }
                    if (two == "=>") { tokens.Add(new ExprToken { Kind = ExprTokenKind.Arrow, Text = "=>" }); i += 2; continue; }
                    if (two == "**" || two == "//" || two == "==" || two == "/=" || two == "<=" || two == ">=")
                    {
                        tokens.Add(new ExprToken { Kind = ExprTokenKind.Operator, Text = two, RawText = two });
                        i += 2;
                        continue;
                    }
                }

                switch (c)
                {
                    case '(': tokens.Add(new ExprToken { Kind = ExprTokenKind.LParen, Text = "(" }); break;
                    case ')': tokens.Add(new ExprToken { Kind = ExprTokenKind.RParen, Text = ")" }); break;
                    case '[': tokens.Add(new ExprToken { Kind = ExprTokenKind.LBracket, Text = "[" }); break;
                    case ']': tokens.Add(new ExprToken { Kind = ExprTokenKind.RBracket, Text = "]" }); break;
                    case ',': tokens.Add(new ExprToken { Kind = ExprTokenKind.Comma, Text = "," }); break;
                    case ':': tokens.Add(new ExprToken { Kind = ExprTokenKind.Colon, Text = ":" }); break;
                    case '%': tokens.Add(new ExprToken { Kind = ExprTokenKind.Percent, Text = "%" }); break;
                    case '=': tokens.Add(new ExprToken { Kind = ExprTokenKind.Assign, Text = "=" }); break;
                    case '+':
                    case '-':
                    case '*':
                    case '/':
                    case '<':
                    case '>':
                        tokens.Add(new ExprToken { Kind = ExprTokenKind.Operator, Text = c.ToString(), RawText = c.ToString() });
                        break;
                    default:
                        tokens.Add(new ExprToken { Kind = ExprTokenKind.Operator, Text = c.ToString(), RawText = c.ToString() });
                        break;
                }
                i++;
            }

            tokens.Add(new ExprToken { Kind = ExprTokenKind.Eof, Text = string.Empty });
            return tokens;
        }

        private static string ConvertBozToCSharpIntLiteral(string digits, char baseCh)
        {
            string clean = Regex.Replace(digits ?? string.Empty, @"\s+", string.Empty);
            try
            {
                if (baseCh == 'Z' || baseCh == 'X')
                {
                    long v = Convert.ToInt64(clean, 16);
                    return (v >= int.MinValue && v <= int.MaxValue) ? ((int)v).ToString(CultureInfo.InvariantCulture) : ("0x" + clean);
                }
                if (baseCh == 'B')
                {
                    long v = Convert.ToInt64(clean, 2);
                    return v <= int.MaxValue ? ((int)v).ToString(CultureInfo.InvariantCulture) : (v.ToString(CultureInfo.InvariantCulture) + "L");
                }
                if (baseCh == 'O')
                {
                    long v = Convert.ToInt64(clean, 8);
                    return v <= int.MaxValue ? ((int)v).ToString(CultureInfo.InvariantCulture) : (v.ToString(CultureInfo.InvariantCulture) + "L");
                }
            }
            catch { }
            return "0";
        }

        private static bool IsKnownCustomOperatorName(string name)
        {
            switch ((name ?? string.Empty).ToUpperInvariant())
            {
                case "EPSEQ":
                case "EPSNE":
                case "EPSGT":
                case "EPSGE":
                case "EPSLT":
                case "EPSLE":
                case "SEQ":
                case "NSEQ":
                case "ISEQ":
                case "NISEQ":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsDottedOperatorAhead(string expr, int dotIndex)
        {
            return Regex.IsMatch(expr.Substring(dotIndex), @"^\.(TRUE|FALSE|AND|OR|NOT|EQV|NEQV|XOR|EQ|NE|LT|LE|GT|GE)\.", RegexOptions.IgnoreCase);
        }

        private static string NormalizeNumericLiteral(string rawNum, bool hasDot, bool hasExp)
        {
            string s = rawNum.Replace('d', 'E').Replace('D', 'E').Replace('e', 'E');
            if (s.StartsWith(".")) s = "0" + s;
            int eIdx = s.IndexOf('E');
            if (eIdx > 0 && s[eIdx - 1] == '.') s = s.Insert(eIdx, "0");
            else if (eIdx < 0 && s.EndsWith(".")) s = s + "0";
            return s;
        }

        private sealed class ParserState
        {
            private readonly FortranExpressionParser _owner;
            private readonly List<ExprToken> _tokens;
            private readonly SymbolContext _context;
            private string _expectedElemType;
            private readonly List<string> _preamble;
            private readonly bool _allowLambda;
            private int _pos;

            public ParserState(
                FortranExpressionParser owner,
                List<ExprToken> tokens,
                SymbolContext context,
                string expectedElemType,
                List<string> preamble,
                bool allowLambda)
            {
                _owner = owner;
                _tokens = tokens;
                _context = context;
                _expectedElemType = expectedElemType;
                _preamble = preamble;
                _allowLambda = allowLambda;
            }

            public bool IsAtEnd { get { return Peek().Kind == ExprTokenKind.Eof; } }
            public bool HasRemainingTokens { get { return !IsAtEnd; } }

            public ExprToken Peek(int offset = 0)
            {
                int idx = _pos + offset;
                return idx < _tokens.Count ? _tokens[idx] : _tokens[_tokens.Count - 1];
            }

            public ExprToken Advance()
            {
                ExprToken t = Peek();
                if (_pos < _tokens.Count - 1) _pos++;
                return t;
            }

            public bool Match(ExprTokenKind kind)
            {
                if (Peek().Kind == kind) { Advance(); return true; }
                return false;
            }

            public ExprResult ParseTop()
            {
                return ParseEquiv();
            }

            private ExprResult ParseEquiv()
            {
                ExprResult left = ParseOr();
                while (Peek().Kind == ExprTokenKind.Operator && (Peek().Text == ".EQV." || Peek().Text == ".NEQV." || Peek().Text == ".XOR."))
                {
                    string op = Advance().Text;
                    ExprResult right = ParseOr();
                    string csOp = op == ".EQV." ? " == " : " != ";
                    string lc = WrapIfNeeded(_owner.EnsureBooleanCSharp(left.Code, left));
                    string rc = WrapIfNeeded(_owner.EnsureBooleanCSharp(right.Code, right));
                    left = new ExprResult { Code = lc + csOp + rc, ElementType = "bool" };
                }
                return left;
            }

            private ExprResult ParseOr()
            {
                ExprResult left = ParseAnd();
                while (Peek().Kind == ExprTokenKind.Operator && Peek().Text == ".OR.")
                {
                    Advance();
                    ExprResult right = ParseAnd();
                    left = BuildLogicalBinary(left, right, " || ");
                }
                return left;
            }

            private ExprResult ParseAnd()
            {
                ExprResult left = ParseNot();
                while (Peek().Kind == ExprTokenKind.Operator && Peek().Text == ".AND.")
                {
                    Advance();
                    ExprResult right = ParseNot();
                    left = BuildLogicalBinary(left, right, " && ");
                }
                return left;
            }

            private ExprResult ParseNot()
            {
                if (Peek().Kind == ExprTokenKind.Operator && Peek().Text == ".NOT.")
                {
                    Advance();
                    ExprResult inner = ParseNot();
                    if (inner.IsArray)
                    {
                        _owner._markRuntimeUsed();
                        return new ExprResult { Code = "ArrayNot(" + inner.Code + ")", ElementType = "bool", Rank = inner.Rank };
                    }
                    if (inner.ElementType == "int")
                    {
                        return new ExprResult { Code = "(" + inner.Code + " == 0)", ElementType = "bool" };
                    }
                    return new ExprResult { Code = "!" + WrapIfNeeded(inner.Code), ElementType = "bool" };
                }
                return ParseRelational();
            }

            private ExprResult ParseRelational()
            {
                string savedExpected = _expectedElemType;
                if (string.Equals(savedExpected, "bool", StringComparison.Ordinal))
                    _expectedElemType = null;
                try
                {
                    ExprResult left = ParseConcat();
                    string prevChainRightCode = null;
                    string prevChainOp = null;
                    while (Peek().Kind == ExprTokenKind.Operator && (IsRelationalOp(Peek().Text) || Peek().IsCustomOp))
                    {
                        _expectedElemType = null;
                        ExprToken opTok = Advance();
                        string op = opTok.Text;
                        ExprResult right = ParseConcat();

                        if (opTok.IsCustomOp)
                        {
                            left = BuildCustomDottedOp(op, left, right);
                            prevChainRightCode = null;
                            prevChainOp = null;
                            continue;
                        }

                        string csOp = MapRelationalOp(op);

                        if (left.IsArray || right.IsArray)
                        {
                            _owner._markRuntimeUsed();
                            string fn = MapArrayRelMethod(csOp);
                            int rank = Math.Max(left.Rank, right.Rank);
                            left = new ExprResult
                            {
                                Code = fn + "(" + left.Code + ", " + right.Code + ")",
                                ElementType = "bool",
                                Rank = rank
                            };
                            prevChainRightCode = null;
                            prevChainOp = null;
                            continue;
                        }

                        if (left.ElementType == "string" || right.ElementType == "string")
                        {
                            _owner._markRuntimeUsed();
                            if (csOp == " == ")
                                left = new ExprResult { Code = "FortranStringEquals(" + left.Code + ", " + right.Code + ")", ElementType = "bool" };
                            else if (csOp == " != ")
                                left = new ExprResult { Code = "!FortranStringEquals(" + left.Code + ", " + right.Code + ")", ElementType = "bool" };
                            else
                            {
                                string cmp = "string.CompareOrdinal((" + left.Code + " ?? string.Empty).TrimEnd(), (" + right.Code + " ?? string.Empty).TrimEnd())";
                                left = new ExprResult { Code = "(" + cmp + csOp + "0)", ElementType = "bool" };
                            }
                            prevChainRightCode = null;
                            prevChainOp = null;
                            continue;
                        }

                        bool isOrderOp = (csOp == " < " || csOp == " <= " || csOp == " > " || csOp == " >= ");
                        if (left.ElementType == "bool" && isOrderOp && prevChainRightCode != null)
                        {
                            string mid = prevChainRightCode;
                            left = new ExprResult { Code = "(" + left.Code + " && " + mid + csOp + right.Code + ")", ElementType = "bool" };
                            prevChainRightCode = right.Code;
                            prevChainOp = csOp;
                            continue;
                        }

                        if (left.ElementType == "bool" && (right.ElementType == "int" || right.ElementType == "double" || right.ElementType == "float"))
                        {
                            string lInt = "(" + left.Code + " ? 1 : 0)";
                            left = new ExprResult { Code = "(" + lInt + csOp + right.Code + ")", ElementType = "bool" };
                            prevChainRightCode = null;
                            prevChainOp = null;
                            continue;
                        }
                        if (right.ElementType == "bool" && (left.ElementType == "int" || left.ElementType == "double" || left.ElementType == "float"))
                        {
                            string rInt = "(" + right.Code + " ? 1 : 0)";
                            left = new ExprResult { Code = "(" + left.Code + csOp + rInt + ")", ElementType = "bool" };
                            prevChainRightCode = null;
                            prevChainOp = null;
                            continue;
                        }

                        left = new ExprResult { Code = left.Code + csOp + right.Code, ElementType = "bool" };
                        prevChainRightCode = isOrderOp ? right.Code : null;
                        prevChainOp = isOrderOp ? csOp : null;
                    }
                    return left;
                }
                finally
                {
                    _expectedElemType = savedExpected;
                }
            }

            private ExprResult BuildCustomDottedOp(string opText, ExprResult left, ExprResult right)
            {
                string fnName = _context.ResolveOperatorFunction(opText);
                if (string.IsNullOrEmpty(fnName))
                {
                    switch (opText.ToUpperInvariant())
                    {
                        case ".EPSGT.": fnName = "GT_operator"; break;
                        case ".EPSGE.": fnName = "GE_operator"; break;
                        case ".EPSEQ.": fnName = "EQ_operator"; break;
                        case ".EPSLE.": fnName = "LE_operator"; break;
                        case ".EPSLT.": fnName = "LT_operator"; break;
                        case ".SEQ.": fnName = "sameChars"; break;
                        case ".NSEQ.": fnName = "nSameChars"; break;
                        case ".ISEQ.": fnName = "strEq"; break;
                        case ".NISEQ.": fnName = "nStrEq"; break;
                        default: fnName = FortranIdentifierHelper.SanitizeIdentifier(opText.Trim('.')); break;
                    }
                }
                SubroutineSignature sig = _context.ResolveSubroutine(fnName, out ModuleDefinition opOwnerMod) ?? _owner._resolveSubroutineGlobal?.Invoke(fnName, _context, 2, true);
                if (sig != null && !string.IsNullOrEmpty(sig.OwnerModule))
                {
                    _context.ReferencedExternalModules.Add(sig.OwnerModule);
                }
                string callTarget = sig != null ? sig.Name : fnName;
                if (opOwnerMod != null && sig != null && _owner._qualifyModuleMember != null)
                    callTarget = _owner._qualifyModuleMember(_context, opOwnerMod, sig.Name);
                string retType = (sig != null && !string.IsNullOrEmpty(sig.ReturnElementType)) ? sig.ReturnElementType : "bool";
                string lCode = (sig != null && sig.Parameters.Count >= 1) ? _owner.CoerceScalarForAssignment(left, sig.Parameters[0].CSharpType) : left.Code;
                string rCode = (sig != null && sig.Parameters.Count >= 2) ? _owner.CoerceScalarForAssignment(right, sig.Parameters[1].CSharpType) : right.Code;
                return new ExprResult { Code = callTarget + "(" + lCode + ", " + rCode + ")", ElementType = retType };
            }

            private ExprResult ParseConcat()
            {
                ExprResult left = ParseAddSub();
                while (Peek().Kind == ExprTokenKind.Operator && Peek().Text == "//")
                {
                    Advance();
                    ExprResult right = ParseAddSub();
                    left = new ExprResult { Code = left.Code + " + " + right.Code, ElementType = "string", Rank = Math.Max(left.Rank, right.Rank) };
                }
                return left;
            }

            private ExprResult ParseAddSub()
            {
                ExprResult left = ParseMulDiv();
                while (Peek().Kind == ExprTokenKind.Operator && (Peek().Text == "+" || Peek().Text == "-"))
                {
                    string op = Advance().Text;
                    ExprResult right = ParseMulDiv();
                    left = BuildArithmeticBinary(left, right, op);
                }
                return left;
            }

            private ExprResult ParseMulDiv()
            {
                ExprResult left = ParseUnary();
                while (Peek().Kind == ExprTokenKind.Operator && (Peek().Text == "*" || Peek().Text == "/"))
                {
                    string op = Advance().Text;
                    ExprResult right = ParseUnary();
                    left = BuildArithmeticBinary(left, right, op);
                }
                return left;
            }

            private ExprResult ParseUnary()
            {
                if (Peek().Kind == ExprTokenKind.Operator && (Peek().Text == "+" || Peek().Text == "-"))
                {
                    string op = Advance().Text;
                    ExprResult operand = ParseUnary();
                    if (op == "+") return operand;
                    if (operand.IsArray)
                    {
                        _owner._markRuntimeUsed();
                        return new ExprResult { Code = "ArrayNeg(" + operand.Code + ")", ElementType = operand.ElementType, Rank = operand.Rank };
                    }
                    string code = (operand.IsIntLiteral || operand.IsFloatLiteral || operand.IsLValue ||
                                   (operand.Code.StartsWith("(") && FindMatchingParen(operand.Code, 0) == operand.Code.Length - 1))
                        ? ("-" + operand.Code)
                        : ("-(" + operand.Code + ")");
                    return new ExprResult
                    {
                        Code = code,
                        ElementType = operand.ElementType,
                        IsIntLiteral = operand.IsIntLiteral,
                        IsFloatLiteral = operand.IsFloatLiteral
                    };
                }
                return ParsePower();
            }

            private ExprResult ParsePower()
            {
                ExprResult left = ParsePostfix();
                if (Peek().Kind == ExprTokenKind.Operator && Peek().Text == "**")
                {
                    Advance();
                    ExprResult right = ParseUnary(); // Fortran allows unary +/- on right of **, and ** is right-associative!
                    if (left.IsArray || right.IsArray)
                    {
                        _owner._markRuntimeUsed();
                        return new ExprResult { Code = "ArrayPow(" + left.Code + ", " + right.Code + ")", ElementType = "double", Rank = Math.Max(left.Rank, right.Rank) };
                    }
                    if (left.ElementType == "FortranComplex" || right.ElementType == "FortranComplex")
                    {
                        _owner._markRuntimeUsed();
                        return new ExprResult { Code = "FortranComplex.Pow(" + left.Code + ", " + right.Code + ")", ElementType = "FortranComplex" };
                    }
                    if (left.ElementType == "int" && right.ElementType == "int")
                    {
                        _owner._markRuntimeUsed();
                        return new ExprResult { Code = "IntPow(" + left.Code + ", " + right.Code + ")", ElementType = "int" };
                    }
                    return new ExprResult { Code = "Math.Pow(" + left.Code + ", " + right.Code + ")", ElementType = "double" };
                }
                return left;
            }

            private ExprResult ParsePostfix()
            {
                ExprResult cur = ParsePrimary();

                while (true)
                {
                    if (Peek().Kind == ExprTokenKind.Percent)
                    {
                        Advance();
                        if (Peek().Kind != ExprTokenKind.Identifier) break;
                        string rawField = Advance().Text;
                        DerivedTypeInfo ownerType = cur.IsDerivedType ? _context.ResolveType(cur.ElementType) : null;

                        // Parent component access via EXTENDS: obj%parentType%field -> flattened obj.field
                        if (ownerType != null && !string.IsNullOrEmpty(ownerType.BaseTypeName) &&
                            string.Equals(rawField, ownerType.BaseTypeName, StringComparison.OrdinalIgnoreCase))
                        {
                            DerivedTypeInfo baseDt = _context.ResolveType(ownerType.BaseTypeName);
                            cur = new ExprResult
                            {
                                Code = cur.Code,
                                ElementType = baseDt != null ? baseDt.Name : ownerType.BaseTypeName,
                                Rank = 0,
                                IsDerivedType = true,
                                IsLValue = cur.IsLValue
                            };
                            continue;
                        }

                        // Type-bound procedure invocation: obj%proc(args)
                        if (ownerType != null && ownerType.TypeBoundProcedures != null &&
                            ownerType.TypeBoundProcedures.TryGetValue(rawField, out string boundTarget) &&
                            Peek().Kind == ExprTokenKind.LParen)
                        {
                            List<RawArg> methodArgs = ParseParenArgList();
                            SubroutineSignature boundSig = _context.ResolveSubroutine(boundTarget);
                            if (boundSig == null && _owner._resolveSubroutineGlobal != null)
                                boundSig = _owner._resolveSubroutineGlobal(boundTarget, _context, methodArgs.Count + 1, true);
                            var callArgStrs = new List<string>();
                            string retElem = (boundSig != null && !string.IsNullOrEmpty(boundSig.ReturnElementType)) ? boundSig.ReturnElementType : "double";
                            if (boundSig != null && boundSig.Parameters.Count > 1)
                            {
                                int startP = 1; // index 0 is PASS(this) receiver
                                for (int pi = 0; pi < methodArgs.Count && (pi + startP) < boundSig.Parameters.Count; pi++)
                                {
                                    SubroutineParameter sp = boundSig.Parameters[pi + startP];
                                    ExprResult ma = ParseSubExpr(methodArgs[pi].ValueText, sp.CSharpType);
                                    if (!string.IsNullOrEmpty(sp.Modifier) && ma.IsLValue) callArgStrs.Add(sp.Modifier + " " + ma.Code);
                                    else callArgStrs.Add(_owner.CoerceScalarForAssignment(ma, sp.CSharpType));
                                }
                            }
                            else
                            {
                                foreach (RawArg ma in methodArgs) callArgStrs.Add(ParseSubExpr(ma.ValueText, null).Code);
                            }
                            cur = new ExprResult
                            {
                                Code = cur.Code + "." + FortranIdentifierHelper.SanitizeIdentifier(rawField) + "(" + string.Join(", ", callArgStrs) + ")",
                                ElementType = retElem,
                                Rank = (boundSig != null && boundSig.IsReturnArray) ? Math.Max(1, boundSig.ReturnRank) : 0,
                                IsDerivedType = _context.ResolveType(retElem) != null
                            };
                            continue;
                        }

                        VariableInfo fieldInfo = _context.ResolveFieldInfo(ownerType, rawField);
                        string fieldCsName = fieldInfo != null ? fieldInfo.Name : FortranIdentifierHelper.SanitizeIdentifier(rawField);
                        string nextElemType = fieldInfo != null ? fieldInfo.CSharpType : "double";
                        int nextRank = fieldInfo != null && fieldInfo.IsArray ? Math.Max(1, fieldInfo.Rank) : 0;
                        bool nextIsDerived = fieldInfo != null && fieldInfo.IsDerivedType;

                        if (cur.IsArray && cur.IsDerivedType)
                        {
                            string projCode = cur.Rank == 1
                                ? ("Array.ConvertAll(" + cur.Code + " ?? new " + _owner.QualifyType(_context, cur.ElementType) + "[0], _m => _m." + fieldCsName + ")")
                                : cur.Code;
                            cur = new ExprResult
                            {
                                Code = projCode,
                                ElementType = nextElemType,
                                Rank = cur.Rank,
                                IsDerivedType = nextIsDerived,
                                IsLValue = true,
                                ResolvedVar = fieldInfo,
                                ArrayMemberBase = cur.Code,
                                ArrayMemberField = fieldCsName,
                                ArrayMemberRank = cur.Rank,
                                ArrayMemberCharLen = fieldInfo != null ? fieldInfo.CharLength : 0
                            };
                            continue;
                        }

                        cur = new ExprResult
                        {
                            Code = cur.Code + "." + fieldCsName,
                            ElementType = nextElemType,
                            Rank = nextRank,
                            IsDerivedType = nextIsDerived,
                            IsLValue = true,
                            ResolvedVar = fieldInfo
                        };
                        continue;
                    }

                    if (Peek().Kind == ExprTokenKind.LParen)
                    {
                        List<RawArg> rawArgs = ParseParenArgList();
                        cur = ApplyParenPostfix(cur, rawArgs);
                        continue;
                    }

                    break;
                }

                return cur;
            }

            private ExprResult ApplyParenPostfix(ExprResult target, List<RawArg> rawArgs)
            {
                VariableInfo v = target.ResolvedVar;
                // 0. Indexing an array field on an array-of-structs projection: arr(:)%field(k)
                if (target.IsArrayMemberProjection && v != null && v.IsArray && !rawArgs.Any(a => a.HasSliceColon))
                {
                    var fieldIndices = new List<string>();
                    for (int d = 0; d < rawArgs.Count; d++)
                    {
                        ExprResult idxRes = ParseSubExpr(rawArgs[d].ValueText, "int");
                        string idxCode = CoerceIndexResult(idxRes);
                        string lb = (v.Dimensions != null && d < v.Dimensions.Count && !string.IsNullOrEmpty(v.Dimensions[d].LowerBound))
                            ? ParseSubExpr(v.Dimensions[d].LowerBound, "int").Code
                            : "1";
                        fieldIndices.Add(_owner.AdjustIndexToZeroBased(idxCode, lb));
                    }
                    string idxSuffix = "[" + string.Join(", ", fieldIndices) + "]";
                    string indexedField = target.ArrayMemberField + idxSuffix;
                    string projCode = target.Code;
                    if (projCode.LastIndexOf("=> _m.", StringComparison.Ordinal) > 0 && projCode.EndsWith(")"))
                    {
                        projCode = projCode.Substring(0, projCode.Length - 1) + idxSuffix + ")";
                    }

                    return new ExprResult
                    {
                        Code = projCode,
                        ElementType = target.ElementType,
                        Rank = target.Rank,
                        IsDerivedType = target.IsDerivedType,
                        IsLValue = true,
                        ArrayMemberBase = target.ArrayMemberBase,
                        ArrayMemberField = indexedField,
                        ArrayMemberRank = target.ArrayMemberRank,
                        ArrayMemberCharLen = target.ArrayMemberCharLen,
                        ResolvedVar = new VariableInfo
                        {
                            Name = v.Name,
                            RawName = v.RawName,
                            CSharpType = v.CSharpType,
                            CharLength = v.CharLength,
                            CharLengthExpr = v.CharLengthExpr,
                            IsAssumedCharLength = v.IsAssumedCharLength,
                            IsDerivedType = v.IsDerivedType,
                            IsArray = false
                        }
                    };
                }

                // 1. Substring on scalar string: e.g., s(1:4), obj%name(1:lx), desc_Plane(i)(1:4)
                if (target.ElementType == "string" && !target.IsArray && rawArgs.Count == 1 && rawArgs[0].HasSliceColon)
                {
                    _owner._markRuntimeUsed();
                    return BuildSubstringExpr(target.Code, rawArgs[0].RawText);
                }

                // 2. Array indexing or array slicing
                if (target.IsArray || (v != null && v.IsArray))
                {
                    if (v != null && v.IsDualRank && rawArgs.Any(a => a.HasSliceColon))
                    {
                        string elemT = target.ElementType ?? "int";
                        string castBase = rawArgs.Count == 1 ? ("((" + elemT + "[])" + target.Code + ")") : ("((" + elemT + "[,])" + target.Code + ")");
                        var castTarget = new ExprResult { Code = castBase, ElementType = target.ElementType, Rank = rawArgs.Count, IsDerivedType = target.IsDerivedType };
                        return BuildSliceReadExpr(castTarget, null, rawArgs);
                    }
                    if (rawArgs.Any(a => a.HasSliceColon))
                    {
                        return BuildSliceReadExpr(target, v, rawArgs);
                    }
                    if (rawArgs.Count == 1)
                    {
                        ExprResult idx0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                        if (idx0.Rank == 1)
                        {
                            _owner._markRuntimeUsed();
                            return new ExprResult
                            {
                                Code = "GetIndexedSlice1D(" + target.Code + ", " + idx0.Code + ")",
                                ElementType = target.ElementType,
                                Rank = 1,
                                IsDerivedType = target.IsDerivedType
                            };
                        }
                    }
                    var indices = new List<string>();
                    for (int d = 0; d < rawArgs.Count; d++)
                    {
                        ExprResult idxRes = ParseSubExpr(rawArgs[d].ValueText, "int");
                        string idxCode = CoerceIndexResult(idxRes);
                        List<ArrayDimension> dimList = (v != null && v.IsDualRank && rawArgs.Count != v.Rank && v.AltDimensions != null && v.AltDimensions.Count == rawArgs.Count) ? v.AltDimensions : (v != null ? v.Dimensions : null);
                        string lb = (dimList != null && d < dimList.Count && !string.IsNullOrEmpty(dimList[d].LowerBound)) ? ParseSubExpr(dimList[d].LowerBound, "int").Code : "1";
                        indices.Add(_owner.AdjustIndexToZeroBased(idxCode, lb));
                    }
                    return new ExprResult
                    {
                        Code = target.Code + "[" + string.Join(", ", indices) + "]",
                        ElementType = target.ElementType,
                        Rank = 0,
                        IsDerivedType = target.IsDerivedType,
                        IsLValue = true,
                        ArrayBaseCode = target.Code,
                        ArrayElementIndices = indices,
                        ResolvedVar = v != null ? new VariableInfo
                        {
                            Name = v.Name,
                            RawName = v.RawName,
                            CSharpType = v.CSharpType,
                            CharLength = v.CharLength,
                            CharLengthExpr = v.CharLengthExpr,
                            IsAssumedCharLength = v.IsAssumedCharLength,
                            IsDerivedType = v.IsDerivedType,
                            IsArray = false
                        } : null
                    };
                }

                // Unresolved identifier followed by single colon slice: fallback to substring
                if (v == null && rawArgs.Count == 1 && rawArgs[0].HasSliceColon)
                {
                    _owner._markRuntimeUsed();
                    return BuildSubstringExpr(target.Code, rawArgs[0].RawText);
                }

                // Fallback indexing/calling
                var argExprs = rawArgs.Select(a => ParseSubExpr(a.ValueText, null)).ToList();
                return new ExprResult
                {
                    Code = target.Code + "(" + string.Join(", ", argExprs.Select(x => x.Code)) + ")",
                    ElementType = target.ElementType,
                    Rank = 0
                };
            }

            private ExprResult ParsePrimary()
            {
                ExprToken t = Peek();

                if (t.Kind == ExprTokenKind.Number)
                {
                    Advance();
                    return new ExprResult
                    {
                        Code = t.Text,
                        ElementType = t.IsIntLiteral ? "int" : "double",
                        IsIntLiteral = t.IsIntLiteral,
                        IsFloatLiteral = t.IsFloatLiteral
                    };
                }

                if (t.Kind == ExprTokenKind.String)
                {
                    Advance();
                    return new ExprResult
                    {
                        Code = t.Text,
                        ElementType = "string",
                        IsStringLiteral = true,
                        RawStringValue = t.RawText
                    };
                }

                if (t.Kind == ExprTokenKind.Bool)
                {
                    Advance();
                    return new ExprResult
                    {
                        Code = t.Text,
                        ElementType = "bool",
                        IsBoolLiteral = true
                    };
                }

                if (t.Kind == ExprTokenKind.LBracket || t.Kind == ExprTokenKind.LArraySlash)
                {
                    return ParseArrayConstructor();
                }

                if (t.Kind == ExprTokenKind.LParen)
                {
                    Advance();
                    if (Peek().Kind == ExprTokenKind.RParen)
                    {
                        Advance();
                        return new ExprResult { Code = "1.0", ElementType = "double", IsFloatLiteral = true };
                    }
                    // Check for Fortran Complex literal: (realExpr, imagExpr) -> two top-level items without '='
                    ExprResult first = ParseTop();
                    if (Peek().Kind == ExprTokenKind.Comma)
                    {
                        Advance();
                        ExprResult second = ParseTop();
                        Match(ExprTokenKind.RParen);
                        _owner._markRuntimeUsed();
                        return new ExprResult
                        {
                            Code = "new FortranComplex(" + first.Code + ", " + second.Code + ")",
                            ElementType = "FortranComplex"
                        };
                    }
                    Match(ExprTokenKind.RParen);
                    return new ExprResult
                    {
                        Code = "(" + first.Code + ")",
                        ElementType = first.ElementType,
                        Rank = first.Rank,
                        IsDerivedType = first.IsDerivedType,
                        IsIntLiteral = first.IsIntLiteral,
                        IsFloatLiteral = first.IsFloatLiteral
                    };
                }

                if (t.Kind == ExprTokenKind.Identifier)
                {
                    string rawIdent = Advance().Text;

                    // Identifier followed immediately by '(' -> call, constructor, substring, or array index!
                    if (Peek().Kind == ExprTokenKind.LParen)
                    {
                        List<RawArg> rawArgs = ParseParenArgList();
                        return ResolveIdentifierInvocation(rawIdent, rawArgs);
                    }

                    // Bare identifier
                    if (!string.IsNullOrEmpty(_context.FunctionResultFortranName) &&
                        !string.IsNullOrEmpty(_context.FunctionResultCSharpName) &&
                        string.Equals(rawIdent, _context.FunctionResultFortranName, StringComparison.OrdinalIgnoreCase))
                    {
                        VariableInfo resVar = _context.FunctionResultVar ?? _context.ResolveVar(rawIdent);
                        string retElemType = resVar != null
                            ? resVar.CSharpType
                            : (!string.IsNullOrEmpty(_context.FunctionResultElementType)
                                ? _context.FunctionResultElementType
                                : (_owner._mapRealToFloat ? "float" : "double"));
                        return new ExprResult
                        {
                            Code = _context.FunctionResultCSharpName,
                            ElementType = retElemType,
                            Rank = resVar != null && resVar.IsArray ? Math.Max(1, resVar.Rank) : 0,
                            IsDerivedType = resVar != null && resVar.IsDerivedType,
                            IsLValue = true,
                            ResolvedVar = resVar
                        };
                    }

                    VariableInfo v = _context.ResolveVar(rawIdent, out ModuleDefinition vOwnerMod);
                    if (v != null)
                    {
                        string csName;
                        if (v.IsCommon && !string.IsNullOrEmpty(v.CommonClassName))
                            csName = v.CommonClassName + "." + v.Name;
                        else if (vOwnerMod != null && _owner._qualifyModuleMember != null)
                            csName = _owner._qualifyModuleMember(_context, vOwnerMod, v.Name);
                        else
                            csName = v.Name;

                        return new ExprResult
                        {
                            Code = csName,
                            ElementType = v.CSharpType,
                            Rank = v.IsArray ? Math.Max(1, v.Rank) : 0,
                            IsDerivedType = v.IsDerivedType,
                            IsLValue = !v.IsConst,
                            IsReadOnlyLValue = v.IsConst || string.Equals(v.Intent, "IN", StringComparison.OrdinalIgnoreCase),
                            ResolvedVar = v
                        };
                    }

                    SubroutineSignature procValSig = _context.ResolveSubroutine(rawIdent, out ModuleDefinition pOwnerMod);
                    if (procValSig != null)
                    {
                        string procRef = (pOwnerMod != null && _owner._qualifyModuleMember != null)
                            ? _owner._qualifyModuleMember(_context, pOwnerMod, procValSig.Name)
                            : procValSig.Name;
                        return new ExprResult
                        {
                            Code = procRef,
                            ElementType = procValSig.IsFunction ? (procValSig.ReturnElementType ?? "double") : "Action",
                            IsLValue = false
                        };
                    }

                    string canonical = _context.ResolveCanonicalIdentifier(rawIdent);
                    // Handle built-in Fortran/IFPORT constants if unresolved
                    string upperId = rawIdent.ToUpperInvariant();
                    if (upperId == "C_NULL_CHAR") return new ExprResult { Code = "\"\\0\"", ElementType = "string", IsStringLiteral = true, RawStringValue = "\0" };
                    if (upperId == "C_NULL_PTR") return new ExprResult { Code = "IntPtr.Zero", ElementType = "IntPtr" };

                    return new ExprResult
                    {
                        Code = canonical,
                        ElementType = "double",
                        IsLValue = true
                    };
                }

                // Fallback consume unknown token
                Advance();
                return new ExprResult { Code = t.Text, ElementType = "double" };
            }

            private ExprResult ResolveIdentifierInvocation(string rawIdent, List<RawArg> rawArgs)
            {
                // 0. If this is the function's own name and it's NOT a recursive function call?
                // Actually if it has '(' in Fortran, either:
                //   a) VariableInfo exists as an array -> array indexing/slice!
                //   b) VariableInfo exists as a scalar string + 1 colon arg -> substring!
                //   c) Derived type constructor -> new TypeName(...)
                //   d) Built-in Fortran intrinsic
                //   e) User/module function (including recursive call!)
                VariableInfo v = _context.ResolveVar(rawIdent, out ModuleDefinition vOwnerMod);
                string resolvedVarCode = null;
                if (v != null)
                {
                    if (!string.IsNullOrEmpty(_context.FunctionResultFortranName) &&
                        !string.IsNullOrEmpty(_context.FunctionResultCSharpName) &&
                        string.Equals(rawIdent, _context.FunctionResultFortranName, StringComparison.OrdinalIgnoreCase))
                    {
                        resolvedVarCode = _context.FunctionResultCSharpName;
                    }
                    else if (v.IsCommon && !string.IsNullOrEmpty(v.CommonClassName))
                    {
                        resolvedVarCode = v.CommonClassName + "." + v.Name;
                    }
                    else if (vOwnerMod != null && _owner._qualifyModuleMember != null)
                    {
                        resolvedVarCode = _owner._qualifyModuleMember(_context, vOwnerMod, v.Name);
                    }
                    else
                    {
                        resolvedVarCode = v.Name;
                    }
                }
                if (v != null && v.IsArray)
                {
                    var varResult = new ExprResult
                    {
                        Code = resolvedVarCode,
                        ElementType = v.CSharpType,
                        Rank = Math.Max(1, v.Rank),
                        IsDerivedType = v.IsDerivedType,
                        IsLValue = true,
                        ResolvedVar = v
                    };
                    return ApplyParenPostfix(varResult, rawArgs);
                }

                // Dummy procedure variable / procedure pointer call: Procs(...) or collect(...)
                if (v != null && v.IsProcedurePointer)
                {
                    SubroutineSignature ifaceSig = _context.ResolveAbstractInterface(v.ProcedureInterfaceName);
                    if (ifaceSig != null)
                    {
                        var cloneSig = new SubroutineSignature
                        {
                            Name = resolvedVarCode ?? v.Name,
                            RawName = v.RawName,
                            IsFunction = ifaceSig.IsFunction,
                            ReturnType = ifaceSig.ReturnType,
                            ReturnElementType = ifaceSig.ReturnElementType,
                            IsReturnArray = ifaceSig.IsReturnArray,
                            ReturnRank = ifaceSig.ReturnRank,
                            Parameters = ifaceSig.Parameters
                        };
                        return BuildResolvedFunctionCall(cloneSig, rawArgs);
                    }
                    var delegateArgs = rawArgs.Select(a => ParseSubExpr(a.ValueText, null).Code).ToList();
                    return new ExprResult
                    {
                        Code = (resolvedVarCode ?? v.Name) + "(" + string.Join(", ", delegateArgs) + ")",
                        ElementType = v.CSharpType == "Action" ? "void" : (v.CSharpType ?? "double")
                    };
                }

                // Substring slice on string variable OR unresolved substring slice (must not fall into intrinsics like DIM/ICHAR)
                if (rawArgs.Count == 1 && rawArgs[0].HasSliceColon &&
                    (v == null || (!v.IsArray && !v.IsDerivedType)))
                {
                    _owner._markRuntimeUsed();
                    return BuildSubstringExpr(resolvedVarCode ?? _context.ResolveCanonicalIdentifier(rawIdent), rawArgs[0].RawText);
                }

                // Generic interface constructor / overload takes precedence over raw struct constructor when an overload matches
                ModuleDefinition genCtorOwner = null;
                if (_owner._resolveGenericOverload != null && _context.ResolveGenericInterface(rawIdent, out genCtorOwner) != null)
                {
                    var probeArgs = rawArgs.Select(a => ParseSubExpr(a.ValueText, null)).ToList();
                    var probeKws = rawArgs.Select(a => a.KeywordName).ToList();
                    SubroutineSignature genCtorSig = _owner._resolveGenericOverload(rawIdent, probeArgs, probeKws, _context);
                    if (genCtorSig != null)
                    {
                        return BuildResolvedFunctionCall(genCtorSig, rawArgs, genCtorOwner);
                    }
                }

                // Derived TYPE constructor (supports positional, partial, and keyword field arguments)
                DerivedTypeInfo typeInfo = _context.ResolveType(rawIdent, out ModuleDefinition tOwnerMod);
                if (typeInfo != null)
                {
                    string qualType = (tOwnerMod != null && _owner._qualifyModuleMember != null)
                        ? _owner._qualifyModuleMember(_context, tOwnerMod, typeInfo.Name)
                        : typeInfo.Name;
                    if (rawArgs.Count == 0 || typeInfo.Fields.Count == 0)
                        return new ExprResult { Code = qualType + ".CreateDefault()", ElementType = typeInfo.Name, IsDerivedType = true };
                    var boundFieldExprs = new RawArg[typeInfo.Fields.Count];
                    int fPos = 0;
                    foreach (RawArg ra in rawArgs)
                    {
                        if (!string.IsNullOrEmpty(ra.KeywordName))
                        {
                            int fIdx = typeInfo.Fields.FindIndex(fl => string.Equals(fl.RawName ?? fl.Name, ra.KeywordName, StringComparison.OrdinalIgnoreCase));
                            if (fIdx >= 0) boundFieldExprs[fIdx] = ra;
                        }
                        else
                        {
                            while (fPos < boundFieldExprs.Length && boundFieldExprs[fPos] != null) fPos++;
                            if (fPos < boundFieldExprs.Length) boundFieldExprs[fPos++] = ra;
                        }
                    }
                    var ctorArgs = new List<string>(typeInfo.Fields.Count);
                    for (int k = 0; k < typeInfo.Fields.Count; k++)
                    {
                        VariableInfo fld = typeInfo.Fields[k];
                        RawArg supplied = boundFieldExprs[k];
                        string rawFieldVal = supplied != null ? supplied.ValueText : (!string.IsNullOrEmpty(fld.InitialValue) ? fld.InitialValue : null);
                        if (rawFieldVal != null)
                        {
                            ExprResult fRes = ParseSubExpr(rawFieldVal, fld.CSharpType);
                            if (fld.IsArray && !fRes.IsArray)
                            {
                                string elemInit = _owner.CoerceScalarForAssignment(fRes, fld.CSharpType);
                                string qElem = _owner.QualifyType(_context, fld.CSharpType);
                                int r = Math.Max(1, Math.Min(fld.Rank, 4));
                                string initBrace = r == 1 ? ("[] { " + elemInit + " }")
                                    : (r == 2 ? ("[,] { { " + elemInit + " } }")
                                    : (r == 3 ? ("[,,] { { { " + elemInit + " } } }") : ("[,,,] { { { { " + elemInit + " } } } }")));
                                ctorArgs.Add("new " + qElem + initBrace);
                            }
                            else if (fld.IsArray && fRes.IsArray && (!string.Equals(fRes.ElementType, fld.CSharpType, StringComparison.OrdinalIgnoreCase) || fRes.Rank != fld.Rank))
                            {
                                _owner._markRuntimeUsed();
                                string qElem = _owner.QualifyType(_context, fld.CSharpType);
                                string fn = fld.Rank <= 1 ? "SeqTo1D" : (fld.Rank == 2 ? "SeqTo2D" : (fld.Rank == 3 ? "SeqTo3D" : "SeqTo4D"));
                                ctorArgs.Add(fn + "<" + qElem + ">(" + fRes.Code + ")");
                            }
                            else
                            {
                                ctorArgs.Add(!fld.IsArray && !fld.IsDerivedType ? _owner.CoerceScalarForAssignment(fRes, fld.CSharpType) : fRes.Code);
                            }
                        }
                        else if (fld.CSharpType == "string" && fld.CharLength > 0 && !fld.IsArray)
                        {
                            ctorArgs.Add("new string(' ', " + fld.CharLength + ")");
                        }
                        else if (fld.IsDerivedType && !fld.IsArray && !fld.IsPointer && !fld.IsAllocatable)
                        {
                            string qf = _owner._qualifyTypeForEmit != null ? _owner._qualifyTypeForEmit(_context, fld.CSharpType, false, 0) : fld.CSharpType;
                            ctorArgs.Add(qf + ".CreateDefault()");
                        }
                        else
                        {
                            string qf = _owner._qualifyTypeForEmit != null ? _owner._qualifyTypeForEmit(_context, fld.CSharpType, fld.IsArray, fld.Rank) : fld.GetCSharpTypeName();
                            ctorArgs.Add("default(" + qf + ")");
                        }
                    }
                    return new ExprResult { Code = "new " + qualType + "(" + string.Join(", ", ctorArgs) + ")", ElementType = typeInfo.Name, IsDerivedType = true };
                }

                if (string.Equals(rawIdent, "NULL", StringComparison.OrdinalIgnoreCase) && rawArgs.Count == 0)
                {
                    return new ExprResult { Code = "null", ElementType = _expectedElemType ?? "object" };
                }

                // Built-in Fortran / IFPORT intrinsic functions (skip EXTERNAL procedures and string variables)
                ExprResult intrinsicRes;
                if ((v == null || (!v.IsExternal && !v.IsArray && v.CSharpType != "string")) &&
                    TryBuildIntrinsicCall(rawIdent, rawArgs, out intrinsicRes))
                {
                    return intrinsicRes;
                }

                // User / module / generic interface / global function call
                SubroutineSignature sig = _context.ResolveSubroutine(rawIdent, out ModuleDefinition sOwnerMod);
                if (sig == null && _owner._resolveGenericOverload != null && _context.ResolveGenericInterface(rawIdent, out ModuleDefinition genOwnerMod) != null)
                {
                    var probeArgs = rawArgs.Select(a => ParseSubExpr(a.ValueText, null)).ToList();
                    var probeKws = rawArgs.Select(a => a.KeywordName).ToList();
                    sig = _owner._resolveGenericOverload(rawIdent, probeArgs, probeKws, _context);
                    if (sig != null) sOwnerMod = genOwnerMod;
                }
                if (sig == null && _owner._resolveSubroutineGlobal != null)
                {
                    sig = _owner._resolveSubroutineGlobal(rawIdent, _context, rawArgs.Count, true);
                }

                if (sig != null)
                {
                    return BuildResolvedFunctionCall(sig, rawArgs, sOwnerMod);
                }

                // Unresolved EXTERNAL function declaration fallback
                if (v != null && v.IsExternal)
                {
                    var extArgs = rawArgs.Select(a => ParseSubExpr(a.ValueText, null).Code).ToList();
                    return new ExprResult
                    {
                        Code = (resolvedVarCode ?? v.Name) + "(" + string.Join(", ", extArgs) + ")",
                        ElementType = v.CSharpType ?? "double"
                    };
                }

                // Unresolved function fallback
                var fallbackArgs = rawArgs.Select(a => ParseSubExpr(a.ValueText, null).Code).ToList();
                string fnName = _context.ResolveCanonicalIdentifier(rawIdent);
                return new ExprResult
                {
                    Code = fnName + "(" + string.Join(", ", fallbackArgs) + ")",
                    ElementType = "double"
                };
            }

            private ExprResult BuildResolvedFunctionCall(SubroutineSignature sig, List<RawArg> rawArgs, ModuleDefinition resolvedOwnerMod = null)
            {
                if (sig.IsFunction && rawArgs.Count == 1 && sig.Parameters.Count >= 1 &&
    !sig.Parameters[0].IsArray && string.IsNullOrEmpty(sig.Parameters[0].Modifier) &&
    sig.Parameters.Skip(1).All(p => p.IsOptional && string.IsNullOrEmpty(p.Modifier)))
                {
                    ExprResult probeElem = ParseSubExpr(rawArgs[0].ValueText, null);
                    if (probeElem.IsArray && (probeElem.Rank == 1 || probeElem.Rank == 2))
                    {
                        string elemTarget = sig.Name;
                        if (!string.IsNullOrEmpty(sig.OwnerClass) &&
                            string.IsNullOrEmpty(sig.OwnerModule) &&
                            (!string.Equals(sig.OwnerClass, _context.CurrentClass, StringComparison.OrdinalIgnoreCase) ||
                             !string.Equals(sig.OwnerNamespace ?? "ConvertedFortran", _context.CurrentNamespace ?? "ConvertedFortran", StringComparison.OrdinalIgnoreCase)))
                        {
                            bool needNs = (!string.IsNullOrEmpty(sig.OwnerNamespace) && sig.OwnerNamespace != _context.CurrentNamespace) ||
                                          _context.ResolveVar(sig.OwnerClass) != null ||
                                          _context.LocalVars.ContainsKey(sig.OwnerClass) ||
                                          _context.ResolveType(sig.OwnerClass) != null;
                            string qual = needNs
                                ? ((!string.IsNullOrEmpty(sig.OwnerNamespace) ? sig.OwnerNamespace : "ConvertedFortran") + "." + sig.OwnerClass)
                                : sig.OwnerClass;
                            elemTarget = qual + "." + sig.Name;
                        }
                        else if (!string.IsNullOrEmpty(sig.OwnerModule))
                        {
                            _context.ReferencedExternalModules.Add(sig.OwnerModule);
                            if (resolvedOwnerMod != null && _owner._qualifyModuleMember != null)
                                elemTarget = _owner._qualifyModuleMember(_context, resolvedOwnerMod, sig.Name);
                            else if (!string.IsNullOrEmpty(sig.OwnerClass))
                                elemTarget = (!string.IsNullOrEmpty(sig.OwnerNamespace) ? (sig.OwnerNamespace + ".") : "") + sig.OwnerClass + "." + sig.Name;
                        }

                        var extraArgs = new List<string>();
                        for (int oi = 1; oi < sig.Parameters.Count; oi++)
                        {
                            string qOpt = _owner.QualifyType(_context, sig.Parameters[oi].ElementType ?? sig.Parameters[oi].CSharpType, sig.Parameters[oi].IsArray, sig.Parameters[oi].Rank);
                            extraArgs.Add(sig.Parameters[oi].IsArray ? "null" : ("default(" + qOpt + ")"));
                        }
                        for (int oi = 0; oi < sig.Parameters.Count; oi++)
                        {
                            if (sig.Parameters[oi].IsOptional) extraArgs.Add(oi == 0 ? "true" : "false");
                        }
                        string evArg = _owner.CoerceScalarForAssignment(new ExprResult { Code = "_ev", ElementType = probeElem.ElementType }, sig.Parameters[0].CSharpType);
                        string allCallArgs = evArg + (extraArgs.Count > 0 ? (", " + string.Join(", ", extraArgs)) : string.Empty);
                        string retElemType = !string.IsNullOrEmpty(sig.ReturnElementType) ? sig.ReturnElementType : (_owner._mapRealToFloat ? "float" : "double");
                        _owner._markRuntimeUsed();
                        return new ExprResult
                        {
                            Code = "ElementalMap(" + probeElem.Code + ", _ev => " + elemTarget + "(" + allCallArgs + "))",
                            ElementType = retElemType,
                            Rank = probeElem.Rank,
                            IsDerivedType = _context.ResolveType(retElemType) != null
                        };
                    }
                }

                var boundArgs = BindCallArguments(sig, rawArgs);
                var csArgs = new List<string>();
                var localTemps = new List<string>();
                var postCopyBacks = new List<string>();

                for (int i = 0; i < sig.Parameters.Count; i++)
                {
                    SubroutineParameter p = sig.Parameters[i];
                    RawArg ra = i < boundArgs.Count ? boundArgs[i] : null;
                    if (ra == null)
                    {
                        // Omitted optional parameter
                        string dummy = _owner._allocTempName();
                        string qualParamType = _owner.QualifyType(_context, p.ElementType ?? p.CSharpType, p.IsArray, p.Rank);
                        string defInit = p.IsArray ? "null" : ("default(" + qualParamType + ")");
                        if (p.Modifier == "ref" || p.Modifier == "out")
                        {
                            localTemps.Add(qualParamType + " " + dummy + " = " + defInit + ";");
                            csArgs.Add((p.Modifier == "out" ? "out " : "ref ") + dummy);
                        }
                        else
                        {
                            csArgs.Add(defInit);
                        }
                        continue;
                    }

                    ExprResult argRes = ParseSubExpr(ra.ValueText, p.IsArray ? null : p.ElementType);
                    if (p.IsArray && p.Rank <= 1 && !string.IsNullOrEmpty(p.ElementType))
                    {
                        if (argRes.IsArray && argRes.Rank == 1 && string.Equals(argRes.ElementType, p.ElementType, StringComparison.OrdinalIgnoreCase))
                        {
                            csArgs.Add((string.IsNullOrEmpty(p.Modifier) ? "" : (p.Modifier + " ")) + argRes.Code);
                            continue;
                        }
                        _owner._markRuntimeUsed();
                        string qualElem = _owner.QualifyType(_context, p.ElementType);
                        string seqTmp = _owner._allocTempName();
                        if (!argRes.IsArray && string.Equals(argRes.ElementType, "object", StringComparison.Ordinal))
                        {
                            localTemps.Add(qualElem + "[] " + seqTmp + " = (" + argRes.Code + " as " + qualElem + "[]) ?? (" + argRes.Code + " is Array ? SeqTo1D<" + qualElem + ">((Array)" + argRes.Code + ") : null);");
                        }
                        else if (argRes.IsArray)
                        {
                            localTemps.Add(qualElem + "[] " + seqTmp + " = SeqTo1D<" + qualElem + ">(" + argRes.Code + ");");
                            if (argRes.IsLValue && !string.Equals(p.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                                postCopyBacks.Add("SeqFrom1D(" + argRes.Code + ", " + seqTmp + ");");
                        }
                        else if (argRes.IsArrayElement && argRes.ArrayElementIndices.Count == 1)
                        {
                            string idxTmp = _owner._allocTempName();
                            localTemps.Add("int " + idxTmp + " = " + argRes.ArrayElementIndices[0] + ";");
                            localTemps.Add(qualElem + "[] " + seqTmp + " = SeqSliceFrom<" + qualElem + ">(" + argRes.ArrayBaseCode + ", " + idxTmp + ");");
                            if (!argRes.IsReadOnlyLValue && !string.Equals(p.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                                postCopyBacks.Add("SeqSliceBack(" + argRes.ArrayBaseCode + ", " + idxTmp + ", " + seqTmp + ");");
                        }
                        else if (argRes.IsArrayElement && argRes.ArrayElementIndices.Count == 2)
                        {
                            string idxTmp = _owner._allocTempName();
                            localTemps.Add("int " + idxTmp + " = (" + argRes.ArrayElementIndices[1] + ") * " + argRes.ArrayBaseCode + ".GetLength(0) + (" + argRes.ArrayElementIndices[0] + ");");
                            localTemps.Add(qualElem + "[] " + seqTmp + " = SeqSliceFrom<" + qualElem + ">(" + argRes.ArrayBaseCode + ", " + idxTmp + ");");
                            if (!argRes.IsReadOnlyLValue && !string.Equals(p.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                                postCopyBacks.Add("SeqSliceBack(" + argRes.ArrayBaseCode + ", " + idxTmp + ", " + seqTmp + ");");
                        }
                        else if (argRes.IsArrayElement && argRes.ArrayElementIndices.Count == 3)
                        {
                            string idxTmp = _owner._allocTempName();
                            localTemps.Add("int " + idxTmp + " = (((" + argRes.ArrayElementIndices[2] + ") * " + argRes.ArrayBaseCode + ".GetLength(1) + (" + argRes.ArrayElementIndices[1] + ")) * " + argRes.ArrayBaseCode + ".GetLength(0) + (" + argRes.ArrayElementIndices[0] + "));");
                            localTemps.Add(qualElem + "[] " + seqTmp + " = SeqSliceFrom<" + qualElem + ">(" + argRes.ArrayBaseCode + ", " + idxTmp + ");");
                            if (!argRes.IsReadOnlyLValue && !string.Equals(p.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                                postCopyBacks.Add("SeqSliceBack(" + argRes.ArrayBaseCode + ", " + idxTmp + ", " + seqTmp + ");");
                        }
                        else
                        {
                            string elemExpr = _owner.CoerceScalarForAssignment(argRes, p.ElementType);
                            localTemps.Add(qualElem + "[] " + seqTmp + " = new " + qualElem + "[] { " + elemExpr + " };");
                            if (argRes.IsLValue && !argRes.IsReadOnlyLValue && !string.Equals(p.Intent, "IN", StringComparison.OrdinalIgnoreCase))
                            {
                                string backExpr = _owner.CoerceScalarForAssignment(new ExprResult { Code = seqTmp + "[0]", ElementType = p.ElementType }, argRes.ElementType);
                                postCopyBacks.Add(argRes.Code + " = " + backExpr + ";");
                            }
                        }
                        csArgs.Add((string.IsNullOrEmpty(p.Modifier) ? "" : (p.Modifier + " ")) + seqTmp);
                        continue;
                    }

                    if (string.IsNullOrEmpty(p.Modifier))
                    {
                        csArgs.Add(_owner.CoerceScalarForAssignment(argRes, p.CSharpType));
                    }
                    else if (argRes.IsLValue && !argRes.IsReadOnlyLValue && (argRes.ElementType == p.ElementType || argRes.IsArray))
                    {
                        csArgs.Add(p.Modifier + " " + argRes.Code);
                    }
                    else
                    {
                        string tmp = _owner._allocTempName();
                        string qualParamType = _owner.QualifyType(_context, p.ElementType ?? p.CSharpType, p.IsArray, p.Rank);
                        if (p.Modifier == "out")
                        {
                            localTemps.Add(qualParamType + " " + tmp + ";");
                            csArgs.Add("out " + tmp);
                        }
                        else
                        {
                            string initVal = _owner.CoerceScalarForAssignment(argRes, p.CSharpType);
                            localTemps.Add(qualParamType + " " + tmp + " = " + initVal + ";");
                            csArgs.Add("ref " + tmp);
                        }
                    }
                }

                // Append presence flags for optional parameters
                for (int i = 0; i < sig.Parameters.Count; i++)
                {
                    if (sig.Parameters[i].IsOptional)
                    {
                        bool present = i < boundArgs.Count && boundArgs[i] != null;
                        csArgs.Add(present ? "true" : "false");
                    }
                }

                string targetName = sig.Name;
                if (!string.IsNullOrEmpty(sig.OwnerClass) && string.IsNullOrEmpty(sig.OwnerModule) &&
                    (!string.Equals(sig.OwnerClass, _context.CurrentClass, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(sig.OwnerNamespace ?? "ConvertedFortran", _context.CurrentNamespace ?? "ConvertedFortran", StringComparison.OrdinalIgnoreCase)))
                {
                    bool needNs = (!string.IsNullOrEmpty(sig.OwnerNamespace) && sig.OwnerNamespace != _context.CurrentNamespace) ||
                                  _context.ResolveVar(sig.OwnerClass) != null ||
                                  _context.LocalVars.ContainsKey(sig.OwnerClass) ||
                                  _context.ResolveType(sig.OwnerClass) != null;
                    string qual = needNs
                        ? ((!string.IsNullOrEmpty(sig.OwnerNamespace) ? sig.OwnerNamespace : "ConvertedFortran") + "." + sig.OwnerClass)
                        : sig.OwnerClass;
                    targetName = qual + "." + sig.Name;
                }
                else if (!string.IsNullOrEmpty(sig.OwnerModule))
                {
                    _context.ReferencedExternalModules.Add(sig.OwnerModule);
                    if (_owner._qualifyModuleMember != null)
                    {
                        ModuleDefinition mOwner = resolvedOwnerMod;
                        if (mOwner == null && !string.IsNullOrEmpty(sig.OwnerClass))
                        {
                            targetName = (!string.IsNullOrEmpty(sig.OwnerNamespace) ? (sig.OwnerNamespace + ".") : "") + sig.OwnerClass + "." + sig.Name;
                        }
                        if (mOwner != null) targetName = _owner._qualifyModuleMember(_context, mOwner, sig.Name);
                    }
                }

                string callCode = targetName + "(" + string.Join(", ", csArgs) + ")";
                string retElem = !string.IsNullOrEmpty(sig.ReturnElementType) ? sig.ReturnElementType : (_owner._mapRealToFloat ? "float" : "double");

                if (localTemps.Count > 0 || postCopyBacks.Count > 0)
                {
                    if (_preamble != null && postCopyBacks.Count == 0)
                    {
                        _preamble.AddRange(localTemps);
                    }
                    else if (_allowLambda)
                    {
                        string retType = string.IsNullOrEmpty(sig.ReturnType) ? "double" : sig.ReturnType;
                        if (postCopyBacks.Count > 0)
                        {
                            string rTmp = _owner._allocTempName();
                            callCode = "((Func<" + retType + ">)(() => { " + string.Join(" ", localTemps) + " " + retType + " " + rTmp + " = " + callCode + "; " + string.Join(" ", postCopyBacks) + " return " + rTmp + "; }))()";
                        }
                        else
                        {
                            callCode = "((Func<" + retType + ">)(() => { " + string.Join(" ", localTemps) + " return " + callCode + "; }))()";
                        }
                    }
                    else
                    {
                        _preamble?.AddRange(localTemps);
                    }
                }

                return new ExprResult
                {
                    Code = callCode,
                    ElementType = retElem,
                    Rank = sig.IsReturnArray ? Math.Max(1, sig.ReturnRank) : 0,
                    IsDerivedType = _context.ResolveType(retElem) != null
                };
            }

            private List<RawArg> BindCallArguments(SubroutineSignature sig, List<RawArg> rawArgs)
            {
                var bound = new RawArg[sig.Parameters.Count];
                int posIdx = 0;
                foreach (RawArg ra in rawArgs)
                {
                    if (!string.IsNullOrEmpty(ra.KeywordName))
                    {
                        int matchIdx = sig.Parameters.FindIndex(p => string.Equals(p.RawName ?? p.Name, ra.KeywordName, StringComparison.OrdinalIgnoreCase));
                        if (matchIdx >= 0) bound[matchIdx] = ra;
                    }
                    else
                    {
                        while (posIdx < bound.Length && bound[posIdx] != null) posIdx++;
                        if (posIdx < bound.Length) bound[posIdx++] = ra;
                    }
                }
                return bound.ToList();
            }

            private bool TryBuildIntrinsicCall(string rawIdent, List<RawArg> rawArgs, out ExprResult result)
            {
                result = null;
                string upper = rawIdent.ToUpperInvariant();

                // Keyword-aware argument extraction helper
                Func<int, string, RawArg> getArg = (pos, kw) =>
                {
                    RawArg byKw = rawArgs.FirstOrDefault(a => string.Equals(a.KeywordName, kw, StringComparison.OrdinalIgnoreCase));
                    if (byKw != null) return byKw;
                    return (pos >= 0 && pos < rawArgs.Count && string.IsNullOrEmpty(rawArgs[pos].KeywordName)) ? rawArgs[pos] : null;
                };

                switch (upper)
                {
                    case "TRIM":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            result = new ExprResult { Code = "(" + a0.Code + ").TrimEnd()", ElementType = "string" };
                            return true;
                        }
                    case "ADJUSTL":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            result = new ExprResult { Code = "(" + a0.Code + ").TrimStart()", ElementType = "string" };
                            return true;
                        }
                    case "ADJUSTR":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            result = new ExprResult { Code = "(" + a0.Code + ").Trim().PadLeft((" + a0.Code + ").Length)", ElementType = "string" };
                            return true;
                        }
                    case "LEN_TRIM":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            result = new ExprResult { Code = "((" + a0.Code + ") ?? string.Empty).TrimEnd().Length", ElementType = "int" };
                            return true;
                        }
                    case "LEN":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            result = new ExprResult { Code = "((" + a0.Code + ") ?? string.Empty).Length", ElementType = "int" };
                            return true;
                        }
                    case "INDEX":
                        {
                            var arg0 = getArg(0, "STRING");
                            var arg1 = getArg(1, "SUBSTRING");
                            if (arg0 == null || arg1 == null) return false;
                            var a0 = ParseSubExpr(arg0.ValueText, "string");
                            var a1 = ParseSubExpr(arg1.ValueText, "string");
                            var back = getArg(2, "BACK");
                            if (a0.IsArray && a0.Rank == 1)
                            {
                                result = new ExprResult
                                {
                                    Code = "Array.ConvertAll(" + a0.Code + " ?? new string[0], _s => ((_s ?? string.Empty).IndexOf(" + a1.Code + ") + 1))",
                                    ElementType = "int",
                                    Rank = 1
                                };
                                return true;
                            }
                            if (back != null)
                            {
                                var bRes = ParseSubExpr(back.ValueText, "bool");
                                _owner._markRuntimeUsed();
                                result = new ExprResult { Code = "FortranIndex(" + a0.Code + ", " + a1.Code + ", " + bRes.Code + ")", ElementType = "int" };
                            }
                            else
                            {
                                result = new ExprResult { Code = "((" + a0.Code + ").IndexOf(" + a1.Code + ") + 1)", ElementType = "int" };
                            }
                            return true;
                        }
                    case "SCAN":
                        {
                            var arg0 = getArg(0, "STRING");
                            var arg1 = getArg(1, "SET");
                            if (arg0 == null || arg1 == null) return false;
                            var a0 = ParseSubExpr(arg0.ValueText, "string");
                            var a1 = ParseSubExpr(arg1.ValueText, "string");
                            var back = getArg(2, "BACK");
                            _owner._markRuntimeUsed();
                            string bArg = back != null ? (", " + ParseSubExpr(back.ValueText, "bool").Code) : "";
                            result = new ExprResult { Code = "FortranScan(" + a0.Code + ", " + a1.Code + bArg + ")", ElementType = "int" };
                            return true;
                        }
                    case "VERIFY":
                        {
                            var arg0 = getArg(0, "STRING");
                            var arg1 = getArg(1, "SET");
                            if (arg0 == null || arg1 == null) return false;
                            var a0 = ParseSubExpr(arg0.ValueText, "string");
                            var a1 = ParseSubExpr(arg1.ValueText, "string");
                            var back = getArg(2, "BACK");
                            _owner._markRuntimeUsed();
                            string bArg = back != null ? (", " + ParseSubExpr(back.ValueText, "bool").Code) : "";
                            result = new ExprResult { Code = "FortranVerify(" + a0.Code + ", " + a1.Code + bArg + ")", ElementType = "int" };
                            return true;
                        }
                    case "REPEAT":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "int");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "FortranRepeat(" + a0.Code + ", " + a1.Code + ")", ElementType = "string" };
                            return true;
                        }
                    case "CHAR":
                    case "ACHAR":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            result = new ExprResult { Code = "((char)(int)(" + a0.Code + ")).ToString()", ElementType = "string" };
                            return true;
                        }
                    case "ICHAR":
                    case "IACHAR":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            result = new ExprResult { Code = "(string.IsNullOrEmpty(" + a0.Code + ") ? 0 : (int)(" + a0.Code + ")[0])", ElementType = "int" };
                            return true;
                        }
                    case "LGE":
                    case "LGT":
                    case "LLE":
                    case "LLT":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "string");
                            string cmpOp = upper == "LGE" ? ">= 0" : (upper == "LGT" ? "> 0" : (upper == "LLE" ? "<= 0" : "< 0"));
                            result = new ExprResult { Code = "(string.CompareOrdinal(" + a0.Code + ", " + a1.Code + ") " + cmpOp + ")", ElementType = "bool" };
                            return true;
                        }
                    case "NEW_LINE":
                        result = new ExprResult { Code = "Environment.NewLine", ElementType = "string" };
                        return true;
                    case "ALLOCATED":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            result = new ExprResult { Code = "(" + a0.Code + " != null)", ElementType = "bool" };
                            return true;
                        }
                    case "ASSOCIATED":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            if (rawArgs.Count >= 2)
                            {
                                var a1 = ParseSubExpr(rawArgs[1].ValueText, null);
                                result = new ExprResult { Code = "object.ReferenceEquals(" + a0.Code + ", " + a1.Code + ")", ElementType = "bool" };
                            }
                            else
                            {
                                result = new ExprResult { Code = "(" + a0.Code + " != null)", ElementType = "bool" };
                            }
                            return true;
                        }
                    case "PRESENT":
                        {
                            if (rawArgs.Count < 1) return false;
                            string argName = rawArgs[0].ValueText.Trim();
                            string clean = FortranIdentifierHelper.UnescapeIdentifier(argName);
                            // Check if parameter exists in visible locals with IsOptional
                            VariableInfo optV = _context.ResolveVar(clean);
                            string pName = optV != null ? optV.Name : FortranIdentifierHelper.SanitizeIdentifier(clean);
                            result = new ExprResult { Code = "_has_" + FortranIdentifierHelper.UnescapeIdentifier(pName), ElementType = "bool" };
                            return true;
                        }
                    case "SIZE":
                        {
                            var arrArg = getArg(0, "ARRAY");
                            if (arrArg == null) return false;
                            var dimArg = getArg(1, "DIM");
                            var a0 = ParseSubExpr(arrArg.ValueText, null);
                            if (dimArg == null)
                                result = new ExprResult { Code = "(" + a0.Code + " == null ? 0 : " + a0.Code + ".Length)", ElementType = "int" };
                            else
                            {
                                var dRes = ParseSubExpr(dimArg.ValueText, "int");
                                result = new ExprResult { Code = a0.Code + ".GetLength(" + _owner.AdjustIndexToZeroBased(dRes.Code, "1") + ")", ElementType = "int" };
                            }
                            return true;
                        }
                    case "LBOUND":
                        {
                            var arrArg = getArg(0, "ARRAY");
                            if (arrArg == null) return false;
                            var dimArg = getArg(1, "DIM");
                            VariableInfo arr = _context.ResolveVar(arrArg.ValueText.Trim());
                            if (dimArg != null)
                            {
                                var dRes = ParseSubExpr(dimArg.ValueText, "int");
                                int dimIdx;
                                if (arr != null && arr.Dimensions != null && int.TryParse(dRes.Code, out dimIdx) && dimIdx >= 1 && dimIdx <= arr.Dimensions.Count)
                                {
                                    var lbRes = ParseSubExpr(arr.Dimensions[dimIdx - 1].LowerBound, "int");
                                    result = new ExprResult { Code = lbRes.Code, ElementType = "int" };
                                    return true;
                                }
                            }
                            result = new ExprResult { Code = "1", ElementType = "int", IsIntLiteral = true };
                            return true;
                        }
                    case "UBOUND":
                        {
                            var arrArg = getArg(0, "ARRAY");
                            if (arrArg == null) return false;
                            var dimArg = getArg(1, "DIM");
                            var a0 = ParseSubExpr(arrArg.ValueText, null);
                            if (dimArg != null)
                            {
                                var dRes = ParseSubExpr(dimArg.ValueText, "int");
                                result = new ExprResult { Code = a0.Code + ".GetLength(" + _owner.AdjustIndexToZeroBased(dRes.Code, "1") + ")", ElementType = "int" };
                            }
                            else
                            {
                                result = new ExprResult { Code = "new int[] { " + a0.Code + ".Length }", ElementType = "int", Rank = 1 };
                            }
                            return true;
                        }
                    case "SHAPE":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ArrayShape(" + a0.Code + ")", ElementType = "int", Rank = 1 };
                            return true;
                        }
                    case "SUM":
                    case "PRODUCT":
                    case "MAXVAL":
                    case "MINVAL":
                        {
                            var arrArg = getArg(0, "ARRAY");
                            if (arrArg == null) return false;
                            var maskArg = getArg(-1, "MASK");
                            var dimArg = getArg(-1, "DIM");
                            var a0 = ParseSubExpr(arrArg.ValueText, null);
                            _owner._markRuntimeUsed();
                            string fn = upper == "SUM" ? "ArraySum" : (upper == "PRODUCT" ? "ArrayProduct" : (upper == "MAXVAL" ? "ArrayMax" : "ArrayMin"));
                            if (maskArg == null && dimArg == null && rawArgs.Count == 2)
                            {
                                var probe = ParseSubExpr(rawArgs[1].ValueText, null);
                                if (probe.IsArray || probe.ElementType == "bool") maskArg = rawArgs[1];
                                else dimArg = rawArgs[1];
                            }
                            if (maskArg != null)
                            {
                                var mRes = ParseSubExpr(maskArg.ValueText, "bool");
                                result = new ExprResult { Code = fn + "(" + a0.Code + ", " + mRes.Code + ")", ElementType = a0.ElementType };
                            }
                            else if (dimArg != null)
                            {
                                var dRes = ParseSubExpr(dimArg.ValueText, "int");
                                result = new ExprResult { Code = fn + "Dim(" + a0.Code + ", " + dRes.Code + ")", ElementType = a0.ElementType, Rank = Math.Max(0, a0.Rank - 1) };
                            }
                            else
                            {
                                result = new ExprResult { Code = fn + "(" + a0.Code + ")", ElementType = a0.ElementType };
                            }
                            return true;
                        }
                    case "ANY":
                    case "ALL":
                    case "COUNT":
                        {
                            var arg0 = getArg(0, "MASK");
                            if (arg0 == null) return false;
                            var mRes = ParseSubExpr(arg0.ValueText, "bool");
                            _owner._markRuntimeUsed();
                            string fn = upper == "ANY" ? "ArrayAny" : (upper == "ALL" ? "ArrayAll" : "ArrayCount");
                            string retT = upper == "COUNT" ? "int" : "bool";
                            result = new ExprResult { Code = fn + "(" + mRes.Code + ")", ElementType = retT };
                            return true;
                        }
                    case "MAXLOC":
                    case "MINLOC":
                        {
                            var arg0 = getArg(0, "ARRAY");
                            if (arg0 == null) return false;
                            var a0 = ParseSubExpr(arg0.ValueText, null);
                            _owner._markRuntimeUsed();
                            string fn = upper == "MAXLOC" ? "ArrayMaxLoc" : "ArrayMinLoc";
                            var dimArg = getArg(-1, "DIM");
                            var maskArg = getArg(-1, "MASK");
                            if (dimArg == null && maskArg == null && rawArgs.Count >= 2 && string.IsNullOrEmpty(rawArgs[1].KeywordName))
                            {
                                var probe = ParseSubExpr(rawArgs[1].ValueText, null);
                                if (probe.IsArray || probe.ElementType == "bool") maskArg = rawArgs[1];
                                else dimArg = rawArgs[1];
                            }
                            if (dimArg != null && a0.Rank <= 1)
                            {
                                string mPart = maskArg != null ? (", " + ParseSubExpr(maskArg.ValueText, "bool").Code) : string.Empty;
                                result = new ExprResult { Code = fn + "Dim(" + a0.Code + mPart + ")", ElementType = "int", Rank = 0 };
                            }
                            else if (maskArg != null)
                            {
                                var mRes = ParseSubExpr(maskArg.ValueText, "bool");
                                result = new ExprResult { Code = fn + "(" + a0.Code + ", " + mRes.Code + ")", ElementType = "int", Rank = 1 };
                            }
                            else
                            {
                                result = new ExprResult { Code = fn + "(" + a0.Code + ")", ElementType = "int", Rank = 1 };
                            }
                            return true;
                        }
                    case "FINDLOC":
                        {
                            var arg0 = getArg(0, "ARRAY");
                            var valArg = getArg(1, "VALUE");
                            if (arg0 == null || valArg == null) return false;
                            var dimArg = getArg(2, "DIM");
                            var a0 = ParseSubExpr(arg0.ValueText, null);
                            var vRes = ParseSubExpr(valArg.ValueText, a0.ElementType);
                            _owner._markRuntimeUsed();
                            if (dimArg != null)
                            {
                                result = new ExprResult { Code = "ArrayFindLocDim(" + a0.Code + ", " + vRes.Code + ")", ElementType = "int" };
                            }
                            else
                            {
                                result = new ExprResult { Code = "ArrayFindLoc(" + a0.Code + ", " + vRes.Code + ")", ElementType = "int", Rank = 1 };
                            }
                            return true;
                        }
                    case "DOT_PRODUCT":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, null);
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranRuntime.DotProduct(" + a0.Code + ", " + a1.Code + ")", ElementType = (a0.ElementType == "int" && a1.ElementType == "int") ? "int" : "double" };
                            return true;
                        }
                    case "MATMUL":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, null);
                            _owner._markRuntimeUsed();
                            int outRank = (a0.Rank == 2 && a1.Rank == 2) ? 2 : 1;
                            result = new ExprResult { Code = "ConvertedFortran.FortranRuntime.MatMul(" + a0.Code + ", " + a1.Code + ")", ElementType = "double", Rank = outRank };
                            return true;
                        }
                    case "TRANSPOSE":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranRuntime.Transpose(" + a0.Code + ")", ElementType = a0.ElementType, Rank = 2 };
                            return true;
                        }

                    case "RESHAPE":
                        {
                            var srcArg = getArg(0, "SOURCE");
                            var shpRaw = getArg(1, "SHAPE");
                            if (srcArg == null || shpRaw == null) return false;
                            var src = ParseSubExpr(srcArg.ValueText, null);
                            var padArg = getArg(2, "PAD");
                            _owner._markRuntimeUsed();
                            string padCode = padArg != null ? (", " + ParseSubExpr(padArg.ValueText, src.ElementType).Code) : string.Empty;
                            List<string> shapeDims = TryExtractShapeConstructorDims(shpRaw.ValueText);
                            if (shapeDims != null && shapeDims.Count == 1)
                            {
                                string d0 = ParseSubExpr(shapeDims[0], "int").Code;
                                result = new ExprResult { Code = "Reshape1D<" + src.ElementType + ">(" + src.Code + ", " + d0 + padCode + ")", ElementType = src.ElementType, Rank = 1 };
                            }
                            else if (shapeDims != null && shapeDims.Count == 2)
                            {
                                string d0 = ParseSubExpr(shapeDims[0], "int").Code;
                                string d1 = ParseSubExpr(shapeDims[1], "int").Code;
                                result = new ExprResult { Code = "Reshape2D<" + src.ElementType + ">(" + src.Code + ", " + d0 + ", " + d1 + padCode + ")", ElementType = src.ElementType, Rank = 2 };
                            }
                            else if (shapeDims != null && shapeDims.Count == 3)
                            {
                                string d0 = ParseSubExpr(shapeDims[0], "int").Code;
                                string d1 = ParseSubExpr(shapeDims[1], "int").Code;
                                string d2 = ParseSubExpr(shapeDims[2], "int").Code;
                                result = new ExprResult { Code = "Reshape3D<" + src.ElementType + ">(" + src.Code + ", " + d0 + ", " + d1 + ", " + d2 + padCode + ")", ElementType = src.ElementType, Rank = 3 };
                            }
                            else
                            {
                                var shp = ParseSubExpr(shpRaw.ValueText, "int");
                                result = new ExprResult { Code = "Reshape2D<" + src.ElementType + ">(" + src.Code + ", " + shp.Code + "[0], " + shp.Code + "[1]" + padCode + ")", ElementType = src.ElementType, Rank = 2 };
                            }
                            return true;
                        }
                    case "MERGE":
                        {
                            var arg0 = getArg(0, "TSOURCE");
                            var arg1 = getArg(1, "FSOURCE");
                            var arg2 = getArg(2, "MASK");
                            if (arg0 == null || arg1 == null || arg2 == null) return false;
                            var ts = ParseSubExpr(arg0.ValueText, null);
                            var fs = ParseSubExpr(arg1.ValueText, ts.ElementType);
                            var mk = ParseSubExpr(arg2.ValueText, "bool");
                            result = new ExprResult { Code = "(" + mk.Code + " ? (" + ts.Code + ") : (" + fs.Code + "))", ElementType = ts.ElementType, Rank = Math.Max(ts.Rank, fs.Rank) };
                            return true;
                        }
                    case "SQRT":
                    case "DSQRT":
                    case "ABS":
                    case "IABS":
                    case "DABS":
                    case "SIN":
                    case "DSIN":
                    case "COS":
                    case "DCOS":
                    case "TAN":
                    case "DTAN":
                    case "ASIN":
                    case "DASIN":
                    case "ACOS":
                    case "DACOS":
                    case "ATAN":
                    case "DATAN":
                    case "SINH":
                    case "DSINH":
                    case "COSH":
                    case "DCOSH":
                    case "TANH":
                    case "DTANH":
                    case "EXP":
                    case "DEXP":
                    case "LOG":
                    case "ALOG":
                    case "DLOG":
                    case "LOG10":
                    case "ALOG10":
                    case "DLOG10":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            string method = MapMathUnaryMethod(upper);
                            if (a0.IsArray)
                            {
                                _owner._markRuntimeUsed();
                                string arrFn = (upper == "ABS" || upper == "IABS" || upper == "DABS") ? "ArrayAbs" : ("ArrayMap(" + a0.Code + ", _v => " + method + "(_v))");
                                if (arrFn.StartsWith("ArrayAbs"))
                                    result = new ExprResult { Code = "ArrayAbs(" + a0.Code + ")", ElementType = a0.ElementType, Rank = a0.Rank };
                                else
                                    result = new ExprResult { Code = arrFn, ElementType = "double", Rank = a0.Rank };
                                return true;
                            }
                            if (a0.ElementType == "FortranComplex" && (upper == "ABS" || upper == "CABS" || upper == "CDABS" || upper == "SQRT" || upper == "CSQRT" || upper == "CDSQRT"))
                            {
                                _owner._markRuntimeUsed();
                                string cfn = upper.Contains("ABS") ? "FortranComplex.Abs" : "FortranComplex.Sqrt";
                                result = new ExprResult { Code = cfn + "(" + a0.Code + ")", ElementType = upper.Contains("ABS") ? "double" : "FortranComplex" };
                                return true;
                            }
                            if (a0.ElementType == "bool" && upper == "ABS")
                            {
                                result = new ExprResult { Code = "Math.Abs(" + a0.Code + " ? -1 : 0)", ElementType = "int" };
                                return true;
                            }
                            string retT = (upper == "IABS" || ((upper == "ABS") && a0.ElementType == "int")) ? "int" : "double";
                            result = new ExprResult { Code = method + "(" + a0.Code + ")", ElementType = retT };
                            return true;
                        }
                    case "CABS":
                    case "CDABS":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "FortranComplex");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "FortranComplex.Abs(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "CSQRT":
                    case "CDSQRT":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "FortranComplex");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "FortranComplex.Sqrt(" + a0.Code + ")", ElementType = "FortranComplex" };
                            return true;
                        }
                    case "CMPLX":
                    case "DCMPLX":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            string a1 = rawArgs.Count >= 2 ? ParseSubExpr(rawArgs[1].ValueText, "double").Code : "0.0";
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "new FortranComplex(" + a0.Code + ", " + a1 + ")", ElementType = "FortranComplex" };
                            return true;
                        }
                    case "AIMAG":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "FortranComplex");
                            result = new ExprResult { Code = "(" + a0.Code + ").Imag", ElementType = "double" };
                            return true;
                        }
                    case "CONJG":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "FortranComplex");
                            result = new ExprResult { Code = "(" + a0.Code + ").Conjugate()", ElementType = "FortranComplex" };
                            return true;
                        }
                    case "ATAN2":
                    case "DATAN2":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "double");
                            result = new ExprResult { Code = "Math.Atan2(" + a0.Code + ", " + a1.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "SIND":
                    case "COSD":
                    case "TAND":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            string fn = upper == "SIND" ? "Math.Sin" : (upper == "COSD" ? "Math.Cos" : "Math.Tan");
                            result = new ExprResult { Code = fn + "((" + a0.Code + ") * Math.PI / 180.0)", ElementType = "double" };
                            return true;
                        }
                    case "ASIND":
                    case "ACOSD":
                    case "ATAND":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            string fn = upper == "ASIND" ? "Math.Asin" : (upper == "ACOSD" ? "Math.Acos" : "Math.Atan");
                            result = new ExprResult { Code = "(" + fn + "(" + a0.Code + ") * 180.0 / Math.PI)", ElementType = "double" };
                            return true;
                        }
                    case "ATAN2D":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "double");
                            result = new ExprResult { Code = "(Math.Atan2(" + a0.Code + ", " + a1.Code + ") * 180.0 / Math.PI)", ElementType = "double" };
                            return true;
                        }
                    case "MAX":
                    case "AMAX1":
                    case "DMAX1":
                    case "MAX0":
                    case "MAX1":
                    case "MIN":
                    case "AMIN1":
                    case "DMIN1":
                    case "MIN0":
                    case "MIN1":
                        {
                            bool isMax = upper.Contains("MAX");
                            string fn = isMax ? "Math.Max" : "Math.Min";
                            var parsed = rawArgs.Select(a => ParseSubExpr(a.ValueText, null)).ToList();
                            if (parsed.Count >= 2)
                            {
                                string acc = parsed[0].Code;
                                bool allInt = parsed.All(p => p.ElementType == "int");
                                for (int k = 1; k < parsed.Count; k++) acc = fn + "(" + acc + ", " + parsed[k].Code + ")";
                                if (upper == "MAX1" || upper == "MIN1") acc = "(int)(" + acc + ")";
                                result = new ExprResult { Code = acc, ElementType = (allInt || upper == "MAX0" || upper == "MIN0" || upper == "MAX1" || upper == "MIN1") ? "int" : "double" };
                                return true;
                            }
                            break;
                        }
                    case "NINT":
                    case "IDNINT":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            if (a0.IsArray && a0.Rank == 1)
                            {
                                result = new ExprResult { Code = "Array.ConvertAll(" + a0.Code + ", _v => (int)Math.Round(_v, MidpointRounding.AwayFromZero))", ElementType = "int", Rank = 1 };
                                return true;
                            }
                            result = new ExprResult { Code = "(int)Math.Round(" + a0.Code + ", MidpointRounding.AwayFromZero)", ElementType = "int" };
                            return true;
                        }
                    case "ANINT":
                    case "DNINT":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            result = new ExprResult { Code = "Math.Round(" + a0.Code + ", MidpointRounding.AwayFromZero)", ElementType = "double" };
                            return true;
                        }
                    case "AINT":
                    case "DINT":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            result = new ExprResult { Code = "Math.Truncate(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "FLOOR":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            result = new ExprResult { Code = "(int)Math.Floor(" + a0.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "CEILING":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            result = new ExprResult { Code = "(int)Math.Ceiling(" + a0.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "DBLE":
                    case "REAL":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            if (a0.ElementType == "FortranComplex")
                            {
                                result = new ExprResult { Code = "(" + a0.Code + ").Real", ElementType = "double" };
                                return true;
                            }
                            result = new ExprResult { Code = "Convert.ToDouble(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "FLOAT":
                    case "SNGL":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            result = new ExprResult { Code = "(float)(" + a0.Code + ")", ElementType = "float" };
                            return true;
                        }
                    case "INT":
                    case "IFIX":
                    case "IDINT":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            result = new ExprResult { Code = "(int)(" + a0.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "SIGN":
                    case "ISIGN":
                    case "DSIGN":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, null);
                            string retT = (upper == "ISIGN" || (a0.ElementType == "int" && a1.ElementType == "int")) ? "int" : "double";
                            result = new ExprResult { Code = "(Math.Abs(" + a0.Code + ") * ((" + a1.Code + ") >= 0 ? 1 : -1))", ElementType = retT };
                            return true;
                        }
                    case "MOD":
                    case "AMOD":
                    case "DMOD":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, null);
                            string retT = (upper == "MOD" && a0.ElementType == "int" && a1.ElementType == "int") ? "int" : "double";
                            result = new ExprResult { Code = "((" + a0.Code + ") % (" + a1.Code + "))", ElementType = retT };
                            return true;
                        }
                    case "MODULO":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, null);
                            _owner._markRuntimeUsed();
                            string retT = (a0.ElementType == "int" && a1.ElementType == "int") ? "int" : "double";
                            result = new ExprResult { Code = "FortranModulo(" + a0.Code + ", " + a1.Code + ")", ElementType = retT };
                            return true;
                        }
                    case "DIM":
                    case "IDIM":
                    case "DDIM":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, null);
                            string retT = (upper == "IDIM" || (a0.ElementType == "int" && a1.ElementType == "int")) ? "int" : "double";
                            result = new ExprResult { Code = "Math.Max(" + (retT == "int" ? "0" : "0.0") + ", (" + a0.Code + ") - (" + a1.Code + "))", ElementType = retT };
                            return true;
                        }
                    case "ASINH":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "Asinh(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "ACOSH":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "Acosh(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "ATANH":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "Atanh(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "DFLOAT":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            result = new ExprResult { Code = "Convert.ToDouble(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "DCOSD":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.DCOSD(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "DSIND":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.DSIND(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "DATAND":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.DATAND(" + a0.Code + ")", ElementType = "double" };
                            return true;
                        }
                    case "LNBLNK":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.LNBLNK(" + a0.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "RINDEX":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "string");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.RINDEX(" + a0.Code + ", " + a1.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "RTC":
                        {
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.RTC()", ElementType = "double" };
                            return true;
                        }
                    case "EOF":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.eof(" + CoerceIntArg(a0) + ")", ElementType = "bool" };
                            return true;
                        }
                    case "IS_IOSTAT_END":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.is_iostat_end(" + CoerceIntArg(a0) + ")", ElementType = "bool" };
                            return true;
                        }
                    case "IERRNO":
                        {
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.IERRNO()", ElementType = "int" };
                            return true;
                        }
                    case "RAISEQQ":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.raiseQQ(" + CoerceIntArg(a0) + ")", ElementType = "int" };
                            return true;
                        }
                    case "SYSTEM":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.SYSTEM(" + a0.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "CHDIR":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "string");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.chdir(" + a0.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "DLANGE":
                        {
                            if (rawArgs.Count < 5) return false;
                            var aNorm = ParseSubExpr(rawArgs[0].ValueText, "string");
                            var aM = ParseSubExpr(rawArgs[1].ValueText, "int");
                            var aN = ParseSubExpr(rawArgs[2].ValueText, "int");
                            var aA = ParseSubExpr(rawArgs[3].ValueText, null);
                            var aLda = ParseSubExpr(rawArgs[4].ValueText, "int");
                            string workArg = rawArgs.Count >= 6 ? (", " + ParseSubExpr(rawArgs[5].ValueText, "double").Code) : "";
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.DLANGE(" + aNorm.Code + ", " + CoerceIntArg(aM) + ", " + CoerceIntArg(aN) + ", " + aA.Code + ", " + CoerceIntArg(aLda) + workArg + ")", ElementType = "double" };
                            return true;
                        }
                    case "CSHIFT":
                        {
                            var arrArg = getArg(0, "ARRAY");
                            var shArg = getArg(1, "SHIFT");
                            if (arrArg == null || shArg == null) return false;
                            var a0 = ParseSubExpr(arrArg.ValueText, null);
                            var sh = ParseSubExpr(shArg.ValueText, "int");
                            var dimArg = getArg(2, "DIM");
                            _owner._markRuntimeUsed();
                            string dStr = dimArg != null ? (", " + CoerceIntArg(ParseSubExpr(dimArg.ValueText, "int"))) : "";
                            result = new ExprResult { Code = "ArrayCShift(" + a0.Code + ", " + CoerceIntArg(sh) + dStr + ")", ElementType = a0.ElementType, Rank = a0.Rank };
                            return true;
                        }
                    case "EOSHIFT":
                        {
                            var arrArg = getArg(0, "ARRAY");
                            var shArg = getArg(1, "SHIFT");
                            if (arrArg == null || shArg == null) return false;
                            var a0 = ParseSubExpr(arrArg.ValueText, null);
                            var sh = ParseSubExpr(shArg.ValueText, "int");
                            var bArg = getArg(2, "BOUNDARY");
                            _owner._markRuntimeUsed();
                            string bStr = bArg != null ? (", " + _owner.CoerceScalarForAssignment(ParseSubExpr(bArg.ValueText, a0.ElementType), a0.ElementType)) : "";
                            result = new ExprResult { Code = "ArrayEOShift(" + a0.Code + ", " + CoerceIntArg(sh) + bStr + ")", ElementType = a0.ElementType, Rank = a0.Rank };
                            return true;
                        }
                    case "PACK":
                        {
                            var arrArg = getArg(0, "ARRAY");
                            var maskArg = getArg(1, "MASK");
                            if (arrArg == null || maskArg == null) return false;
                            var a0 = ParseSubExpr(arrArg.ValueText, null);
                            var mRes = ParseSubExpr(maskArg.ValueText, "bool");
                            var vecArg = getArg(2, "VECTOR");
                            _owner._markRuntimeUsed();
                            string vStr = vecArg != null ? (", " + ParseSubExpr(vecArg.ValueText, a0.ElementType).Code) : "";
                            result = new ExprResult { Code = "ArrayPack(" + a0.Code + ", " + mRes.Code + vStr + ")", ElementType = a0.ElementType, Rank = 1 };
                            return true;
                        }
                    case "TRANSFER":
                        {
                            var srcArg = getArg(0, "SOURCE");
                            var moldArg = getArg(1, "MOLD");
                            if (srcArg == null || moldArg == null) return false;
                            var sRes = ParseSubExpr(srcArg.ValueText, null);
                            var mRes = ParseSubExpr(moldArg.ValueText, null);
                            _owner._markRuntimeUsed();
                            if (mRes.IsArray)
                            {
                                string mt = string.IsNullOrEmpty(mRes.ElementType) ? "int" : mRes.ElementType;
                                result = new ExprResult { Code = "FortranTransferArray<" + mt + ">(" + sRes.Code + ", " + mRes.Code + ")", ElementType = mt, Rank = 1 };
                            }
                            else
                            {
                                string mt = string.IsNullOrEmpty(mRes.ElementType) ? "int" : mRes.ElementType;
                                result = new ExprResult { Code = "FortranTransfer<" + mt + ">(" + sRes.Code + ", default(" + mt + "))", ElementType = mt, Rank = 0 };
                            }
                            return true;
                        }
                    case "DPROD":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "double");
                            result = new ExprResult { Code = "(Convert.ToDouble(" + a0.Code + ") * Convert.ToDouble(" + a1.Code + "))", ElementType = "double" };
                            return true;
                        }
                    case "IAND":
                    case "AND":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "int");
                            result = new ExprResult { Code = "((" + a0.Code + ") & (" + a1.Code + "))", ElementType = "int" };
                            return true;
                        }
                    case "IOR":
                    case "OR":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "int");
                            result = new ExprResult { Code = "((" + a0.Code + ") | (" + a1.Code + "))", ElementType = "int" };
                            return true;
                        }
                    case "XOR":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, null);
                            if (a0.ElementType == "bool" || a1.ElementType == "bool")
                            {
                                result = new ExprResult { Code = "((" + _owner.EnsureBooleanCSharp(a0.Code, a0) + ") ^ (" + _owner.EnsureBooleanCSharp(a1.Code, a1) + "))", ElementType = "bool" };
                            }
                            else
                            {
                                result = new ExprResult { Code = "((" + a0.Code + ") ^ (" + a1.Code + "))", ElementType = "int" };
                            }
                            return true;
                        }
                    case "IEOR":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "int");
                            result = new ExprResult { Code = "((" + a0.Code + ") ^ (" + a1.Code + "))", ElementType = "int" };
                            return true;
                        }
                    case "NOT":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            if (a0.ElementType == "bool")
                                result = new ExprResult { Code = "(!(" + a0.Code + "))", ElementType = "bool" };
                            else
                                result = new ExprResult { Code = "(~(" + a0.Code + "))", ElementType = "int" };
                            return true;
                        }
                    case "IANY":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "FortranIAny(" + a0.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "ISHFT":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "int");
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "FortranIshft(" + a0.Code + ", " + a1.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "BTEST":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "int");
                            result = new ExprResult { Code = "(((" + a0.Code + ") & (1 << (" + a1.Code + "))) != 0)", ElementType = "bool" };
                            return true;
                        }
                    case "IBSET":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "int");
                            result = new ExprResult { Code = "((" + a0.Code + ") | (1 << (" + a1.Code + ")))", ElementType = "int" };
                            return true;
                        }
                    case "IBCLR":
                        {
                            if (rawArgs.Count < 2) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "int");
                            var a1 = ParseSubExpr(rawArgs[1].ValueText, "int");
                            result = new ExprResult { Code = "((" + a0.Code + ") & ~(1 << (" + a1.Code + ")))", ElementType = "int" };
                            return true;
                        }
                    case "HUGE":
                        {
                            var a0 = rawArgs.Count > 0 ? ParseSubExpr(rawArgs[0].ValueText, null) : null;
                            if (a0 != null && a0.ElementType == "int")
                                result = new ExprResult { Code = "int.MaxValue", ElementType = "int" };
                            else if (a0 != null && a0.ElementType == "float")
                                result = new ExprResult { Code = "float.MaxValue", ElementType = "float" };
                            else
                                result = new ExprResult { Code = "double.MaxValue", ElementType = "double" };
                            return true;
                        }
                    case "RANGE":
                        {
                            if (rawArgs.Count != 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            string rVal = a0.ElementType == "int" ? "9" : (a0.ElementType == "long" ? "18" : (a0.ElementType == "float" ? "37" : "307"));
                            result = new ExprResult { Code = rVal, ElementType = "int", IsIntLiteral = true };
                            return true;
                        }
                    case "TINY":
                        result = new ExprResult { Code = "double.Epsilon", ElementType = "double" };
                        return true;
                    case "EPSILON":
                        result = new ExprResult { Code = "2.2204460492503131e-16", ElementType = "double" };
                        return true;
                    case "SELECTED_REAL_KIND":
                    case "SELECTED_INT_KIND":
                    case "KIND":
                        result = new ExprResult { Code = "8", ElementType = "int", IsIntLiteral = true };
                        return true;
                    case "ISNAN":
                    case "IEEE_IS_NAN":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            result = new ExprResult { Code = "double.IsNaN(" + a0.Code + ")", ElementType = "bool" };
                            return true;
                        }
                    case "IEEE_IS_FINITE":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, "double");
                            result = new ExprResult { Code = "(!double.IsNaN(" + a0.Code + ") && !double.IsInfinity(" + a0.Code + "))", ElementType = "bool" };
                            return true;
                        }
                    case "C_LOC":
                        if (_owner._rewriteInteropPointers && rawArgs.Count >= 1)
                        {
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            result = new ExprResult { Code = a0.Code, ElementType = a0.ElementType, Rank = a0.Rank };
                            return true;
                        }
                        break;
                    case "C_ASSOCIATED":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            result = new ExprResult { Code = "((object)(" + a0.Code + ") != null && !object.Equals(" + a0.Code + ", IntPtr.Zero))", ElementType = "bool" };
                            return true;
                        }
                    case "COMMAND_ARGUMENT_COUNT":
                    case "IARGC":
                        result = new ExprResult { Code = "Math.Max(0, Environment.GetCommandLineArgs().Length - 1)", ElementType = "int" };
                        return true;
                    case "LOC":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.LOC(" + a0.Code + ")", ElementType = "int" };
                            return true;
                        }
                    case "SIZEOF":
                        {
                            if (rawArgs.Count < 1) return false;
                            var a0 = ParseSubExpr(rawArgs[0].ValueText, null);
                            _owner._markRuntimeUsed();
                            result = new ExprResult { Code = "ConvertedFortran.FortranPortLib.SIZEOF(" + a0.Code + ")", ElementType = "int" };
                            return true;
                        }
                }

                return false;
            }

            private static List<string> TryExtractShapeConstructorDims(string rawShapeExpr)
            {
                string t = (rawShapeExpr ?? string.Empty).Trim();
                string inner = null;
                if (t.StartsWith("[") && t.EndsWith("]")) inner = t.Substring(1, t.Length - 2).Trim();
                else if (t.StartsWith("(/") && t.EndsWith("/)")) inner = t.Substring(2, t.Length - 4).Trim();
                if (string.IsNullOrEmpty(inner)) return null;
                int dc = inner.IndexOf("::", StringComparison.Ordinal);
                if (dc >= 0) inner = inner.Substring(dc + 2).Trim();
                List<string> dims = SplitTopLevel(inner, ',').Select(s => s.Trim()).Where(s => !string.IsNullOrEmpty(s)).ToList();
                return dims.Count > 0 ? dims : null;
            }

            private static string MapMathUnaryMethod(string upper)
            {
                switch (upper)
                {
                    case "SQRT": case "DSQRT": return "Math.Sqrt";
                    case "ABS": case "IABS": case "DABS": return "Math.Abs";
                    case "SIN": case "DSIN": return "Math.Sin";
                    case "COS": case "DCOS": return "Math.Cos";
                    case "TAN": case "DTAN": return "Math.Tan";
                    case "ASIN": case "DASIN": return "Math.Asin";
                    case "ACOS": case "DACOS": return "Math.Acos";
                    case "ATAN": case "DATAN": return "Math.Atan";
                    case "SINH": case "DSINH": return "Math.Sinh";
                    case "COSH": case "DCOSH": return "Math.Cosh";
                    case "TANH": case "DTANH": return "Math.Tanh";
                    case "EXP": case "DEXP": return "Math.Exp";
                    case "LOG": case "ALOG": case "DLOG": return "Math.Log";
                    case "LOG10": case "ALOG10": case "DLOG10": return "Math.Log10";
                    default: return "Math.Abs";
                }
            }

            private ExprResult BuildSubstringExpr(string targetExpr, string sliceRaw)
            {
                List<string> sp = SplitTopLevel(sliceRaw, ':');
                string sRaw = sp.Count >= 1 ? sp[0].Trim() : string.Empty;
                string eRaw = sp.Count >= 2 ? sp[1].Trim() : string.Empty;
                string s1 = string.IsNullOrEmpty(sRaw) ? "1" : CoerceIndexResult(ParseSubExpr(sRaw, "int"));
                if (string.IsNullOrEmpty(eRaw))
                    return new ExprResult { Code = "GetSubstring(" + targetExpr + ", " + s1 + ")", ElementType = "string" };
                string e1 = CoerceIndexResult(ParseSubExpr(eRaw, "int"));
                return new ExprResult { Code = "GetSubstring(" + targetExpr + ", " + s1 + ", " + e1 + ")", ElementType = "string" };
            }

            private ExprResult BuildSliceReadExpr(ExprResult target, VariableInfo varInfo, List<RawArg> rawArgs)
            {
                _owner._markRuntimeUsed();
                if (rawArgs.Count == 1)
                {
                    SliceBounds b0 = _owner.ParseSliceBounds(rawArgs[0].RawText, target.Code, varInfo, 0, true, _context, _preamble);
                    return new ExprResult
                    {
                        Code = "Slice1D(" + target.Code + ", " + b0.StartZeroBased + ", " + b0.EndZeroBased + (b0.Step == "1" ? "" : ", " + b0.Step) + ")",
                        ElementType = target.ElementType,
                        Rank = 1,
                        IsDerivedType = target.IsDerivedType
                    };
                }
                if (rawArgs.Count == 2)
                {
                    bool d0 = rawArgs[0].HasSliceColon, d1 = rawArgs[1].HasSliceColon;
                    if (!d0 && d1)
                    {
                        string r0 = _owner.AdjustIndexToZeroBased(CoerceIndexResult(ParseSubExpr(rawArgs[0].ValueText, "int")), _owner.GetDimensionLowerBound(varInfo, 0, _context));
                        SliceBounds cb = _owner.ParseSliceBounds(rawArgs[1].RawText, target.Code, varInfo, 1, false, _context, _preamble);
                        return new ExprResult
                        {
                            Code = "SliceRow(" + target.Code + ", " + r0 + ", " + cb.StartZeroBased + ", " + cb.EndZeroBased + (cb.Step == "1" ? "" : ", " + cb.Step) + ")",
                            ElementType = target.ElementType,
                            Rank = 1,
                            IsDerivedType = target.IsDerivedType
                        };
                    }
                    if (d0 && !d1)
                    {
                        SliceBounds rb = _owner.ParseSliceBounds(rawArgs[0].RawText, target.Code, varInfo, 0, false, _context, _preamble);
                        string c0 = _owner.AdjustIndexToZeroBased(CoerceIndexResult(ParseSubExpr(rawArgs[1].ValueText, "int")), _owner.GetDimensionLowerBound(varInfo, 1, _context));
                        return new ExprResult
                        {
                            Code = "SliceCol(" + target.Code + ", " + rb.StartZeroBased + ", " + rb.EndZeroBased + ", " + c0 + (rb.Step == "1" ? "" : ", " + rb.Step) + ")",
                            ElementType = target.ElementType,
                            Rank = 1,
                            IsDerivedType = target.IsDerivedType
                        };
                    }
                    if (d0 && d1)
                    {
                        SliceBounds rb = _owner.ParseSliceBounds(rawArgs[0].RawText, target.Code, varInfo, 0, false, _context, _preamble);
                        SliceBounds cb = _owner.ParseSliceBounds(rawArgs[1].RawText, target.Code, varInfo, 1, false, _context, _preamble);
                        string st = (rb.Step == "1" && cb.Step == "1") ? "" : (", " + rb.Step + ", " + cb.Step);
                        return new ExprResult
                        {
                            Code = "Slice2D(" + target.Code + ", " + rb.StartZeroBased + ", " + rb.EndZeroBased + ", " + cb.StartZeroBased + ", " + cb.EndZeroBased + st + ")",
                            ElementType = target.ElementType,
                            Rank = 2,
                            IsDerivedType = target.IsDerivedType
                        };
                    }
                }

                int outRank;
                string ndCode = _owner.BuildNDSliceRead(target.Code, varInfo, rawArgs.Select(a => a.RawText).ToList(), _context, _preamble, out outRank);
                return new ExprResult { Code = ndCode, ElementType = target.ElementType, Rank = Math.Max(1, outRank), IsDerivedType = target.IsDerivedType };
            }

            private ExprResult ParseArrayConstructor()
            {
                ExprToken open = Advance();
                ExprTokenKind closeKind = open.Kind == ExprTokenKind.LArraySlash ? ExprTokenKind.RArraySlash : ExprTokenKind.RBracket;

                // Collect raw tokens until matching closeKind
                int depth = 1;
                var innerTokens = new List<ExprToken>();
                while (!IsAtEnd)
                {
                    ExprToken tok = Advance();
                    if (tok.Kind == open.Kind) depth++;
                    else if (tok.Kind == closeKind)
                    {
                        depth--;
                        if (depth == 0) break;
                    }
                    innerTokens.Add(tok);
                }

                // Check for optional type-spec :: before elements, e.g. [character(len=12) :: "ALL", ...]
                string explicitType = null;
                int dcIdx = innerTokens.FindIndex(t => t.Kind == ExprTokenKind.DoubleColon);
                if (dcIdx > 0)
                {
                    string typeText = ReconstructTokens(innerTokens.Take(dcIdx));
                    explicitType = MapTypeSpecFromConstructor(typeText);
                    innerTokens = innerTokens.Skip(dcIdx + 1).ToList();
                }

                string elemType = explicitType ?? _expectedElemType;
                List<List<ExprToken>> items = SplitTokenListByTopComma(innerTokens);
                if (items.Count == 0)
                {
                    string t = elemType ?? "double";
                    return new ExprResult { Code = "new " + t + "[0]", ElementType = t, Rank = 1 };
                }

                var chunks = new List<Tuple<string, string, bool>>(); // code, elemType, isArrayChunk
                var scalars = new List<ExprResult>();
                bool hasArrayOrImplied = false;

                foreach (var itemToks in items)
                {
                    string impliedCode;
                    string impliedElemType;
                    if (TryParseImpliedDoTokens(itemToks, out impliedCode, out impliedElemType))
                    {
                        hasArrayOrImplied = true;
                        if (scalars.Count > 0)
                        {
                            string st = elemType ?? InferElementType(scalars);
                            chunks.Add(Tuple.Create("new {T}[] { " + string.Join(", ", scalars.Select(s => _owner.CoerceScalarForAssignment(s, st))) + " }", st, false));
                            scalars.Clear();
                        }
                        if (elemType == null) elemType = impliedElemType;
                        chunks.Add(Tuple.Create(impliedCode, impliedElemType ?? "double", true));
                    }
                    else
                    {
                        var subParser = new ParserState(_owner, WithEof(itemToks), _context, elemType, _preamble, _allowLambda);
                        ExprResult sr = subParser.ParseTop();
                        if (sr.IsArray && sr.Rank == 1)
                        {
                            hasArrayOrImplied = true;
                            if (scalars.Count > 0)
                            {
                                string st = elemType ?? InferElementType(scalars);
                                chunks.Add(Tuple.Create("new {T}[] { " + string.Join(", ", scalars.Select(s => _owner.CoerceScalarForAssignment(s, st))) + " }", st, false));
                                scalars.Clear();
                            }
                            chunks.Add(Tuple.Create(sr.Code, sr.ElementType ?? "double", true));
                        }
                        else
                        {
                            scalars.Add(sr);
                        }
                    }
                }

                string finalElemType = elemType;
                if (finalElemType == null)
                {
                    var allTypes = scalars.Select(s => s.ElementType).Concat(chunks.Select(c => c.Item2)).Where(t => !string.IsNullOrEmpty(t)).ToList();
                    if (allTypes.Any(t => t == "double")) finalElemType = "double";
                    else if (allTypes.Any(t => t == "float")) finalElemType = "float";
                    else if (allTypes.Any(t => t == "string")) finalElemType = "string";
                    else if (allTypes.Any(t => t == "bool")) finalElemType = "bool";
                    else finalElemType = allTypes.Count > 0 ? allTypes[0] : "double";
                }
                if (!hasArrayOrImplied)
                {
                    string itemsJoined = string.Join(", ", scalars.Select(s => _owner.CoerceScalarForAssignment(s, finalElemType)));
                    return new ExprResult
                    {
                        Code = "new " + finalElemType + "[] { " + itemsJoined + " }",
                        ElementType = finalElemType,
                        Rank = 1
                    };
                }

                if (scalars.Count > 0)
                {
                    string itemsJoined = string.Join(", ", scalars.Select(s => _owner.CoerceScalarForAssignment(s, finalElemType)));
                    chunks.Add(Tuple.Create("new " + finalElemType + "[] { " + itemsJoined + " }", finalElemType, false));
                }
                var finalParts = new List<string>();
                foreach (var ch in chunks)
                {
                    if (!ch.Item3)
                    {
                        finalParts.Add(ch.Item1.Replace("new {T}[]", "new " + finalElemType + "[]"));
                    }
                    else if (!string.Equals(ch.Item2, finalElemType, StringComparison.OrdinalIgnoreCase))
                    {
                        if (finalElemType == "double") finalParts.Add("Array.ConvertAll(" + ch.Item1 + ", _cv => Convert.ToDouble(_cv))");
                        else if (finalElemType == "float") finalParts.Add("Array.ConvertAll(" + ch.Item1 + ", _cv => (float)(_cv))");
                        else if (finalElemType == "int") finalParts.Add("Array.ConvertAll(" + ch.Item1 + ", _cv => (int)(_cv))");
                        else finalParts.Add(ch.Item1);
                    }
                    else
                    {
                        finalParts.Add(ch.Item1);
                    }
                }
                _owner._markRuntimeUsed();
                string code = finalParts.Count == 1 ? finalParts[0] : ("ConcatArrays(" + string.Join(", ", finalParts) + ")");
                return new ExprResult { Code = code, ElementType = finalElemType, Rank = 1 };
            }

            private bool TryParseImpliedDoTokens(List<ExprToken> itemToks, out string code, out string elemType)
            {
                code = null;
                elemType = "double";
                if (itemToks.Count < 7 || itemToks[0].Kind != ExprTokenKind.LParen || itemToks[itemToks.Count - 1].Kind != ExprTokenKind.RParen)
                    return false;

                List<ExprToken> inner = itemToks.GetRange(1, itemToks.Count - 2);
                List<List<ExprToken>> parts = SplitTokenListByTopComma(inner);
                if (parts.Count < 3 || parts.Count > 4) return false;

                List<ExprToken> ctrl = parts[1];
                int eqIdx = ctrl.FindIndex(t => t.Kind == ExprTokenKind.Assign);
                if (eqIdx != 1 || ctrl[0].Kind != ExprTokenKind.Identifier) return false;

                string loopVarRaw = ctrl[0].Text;
                string loopVar = FortranIdentifierHelper.SanitizeIdentifier(loopVarRaw);
                string unescLoop = FortranIdentifierHelper.UnescapeIdentifier(loopVar);
                if (_context.ContainsLocalOrParentCSharpName(unescLoop) ||
                    string.Equals(unescLoop, FortranIdentifierHelper.UnescapeIdentifier(_context.FunctionResultCSharpName ?? string.Empty), StringComparison.OrdinalIgnoreCase))
                {
                    loopVar = "_iv_" + unescLoop + "_" + _owner._allocTempName().TrimStart('_');
                }

                var startParser = new ParserState(_owner, WithEof(ctrl.Skip(2).ToList()), _context, "int", _preamble, _allowLambda);
                string startCode = startParser.ParseTop().Code;
                var endParser = new ParserState(_owner, WithEof(parts[2]), _context, "int", _preamble, _allowLambda);
                string endCode = endParser.ParseTop().Code;
                string stepCode = "1";
                if (parts.Count == 4)
                {
                    var stepParser = new ParserState(_owner, WithEof(parts[3]), _context, "int", _preamble, _allowLambda);
                    stepCode = stepParser.ParseTop().Code;
                }

                var loopLocals = new Dictionary<string, VariableInfo>(_context.LocalVars, StringComparer.OrdinalIgnoreCase);
                loopLocals[loopVarRaw] = new VariableInfo { RawName = loopVarRaw, Name = loopVar, CSharpType = "int" };
                var loopCtx = new SymbolContext(
                    _context.SourceFilePath, _context.CurrentNamespace, _context.CurrentClass, _context.CurrentModule,
                    loopLocals, _context.ModuleVars, _context.CommonVars, _context.Types, _context.VisibleSubroutines,
                    _context.GenericInterfaces, _context.SymbolAliases, _context.ImportedCanonicalNames, _context.FormatLabels);
                loopCtx.ParentContext = _context;
                loopCtx.GenericOperators = _context.GenericOperators;
                loopCtx.AbstractInterfaces = _context.AbstractInterfaces;
                loopCtx.VisibleVarOwners = _context.VisibleVarOwners;
                loopCtx.VisibleSubroutineOwners = _context.VisibleSubroutineOwners;
                loopCtx.VisibleTypeOwners = _context.VisibleTypeOwners;
                loopCtx.VisibleGenericOwners = _context.VisibleGenericOwners;
                loopCtx.VisibleAbstractInterfaceOwners = _context.VisibleAbstractInterfaceOwners;
                loopCtx.FunctionResultFortranName = _context.FunctionResultFortranName;
                loopCtx.FunctionResultCSharpName = _context.FunctionResultCSharpName;
                loopCtx.FunctionResultElementType = _context.FunctionResultElementType;
                loopCtx.FunctionResultVar = _context.FunctionResultVar;
                loopCtx.HasImplicitNone = _context.HasImplicitNone;

                var bodyParser = new ParserState(_owner, WithEof(parts[0]), loopCtx, _expectedElemType, null, true);
                ExprResult bodyRes = bodyParser.ParseTop();
                elemType = bodyRes.ElementType ?? "double";

                _owner._markRuntimeUsed();
                code = "ImpliedDo(" + startCode + ", " + endCode + ", " + stepCode + ", " + loopVar + " => " + bodyRes.Code + ")";
                return true;
            }

            private string MapTypeSpecFromConstructor(string typeText)
            {
                string upper = Regex.Replace(typeText, @"\s+", " ").Trim().ToUpperInvariant();
                if (upper.StartsWith("CHARACTER")) return "string";
                if (upper.StartsWith("INTEGER")) return "int";
                if (upper.StartsWith("LOGICAL")) return "bool";
                if (upper.StartsWith("DOUBLE PRECISION")) return "double";
                if (upper.StartsWith("COMPLEX")) return "FortranComplex";
                if (upper.StartsWith("REAL"))
                {
                    if (upper.Contains("8") || upper.Contains("DP") || upper.Contains("64")) return "double";
                    return _owner._mapRealToFloat ? "float" : "double";
                }
                Match tm = Regex.Match(typeText, @"TYPE\s*\(\s*(\w+)\s*\)", RegexOptions.IgnoreCase);
                if (tm.Success) return FortranIdentifierHelper.SanitizeTypeOrNamespaceName(tm.Groups[1].Value);
                return "double";
            }

            private string InferElementType(List<ExprResult> elements)
            {
                if (elements.Any(e => e.ElementType == "string")) return "string";
                if (elements.All(e => e.ElementType == "bool")) return "bool";
                if (elements.All(e => e.ElementType == "int")) return "int";
                if (elements.Any(e => e.ElementType == "FortranComplex")) return "FortranComplex";
                if (elements.Any(e => e.IsDerivedType)) return elements.First(e => e.IsDerivedType).ElementType;
                return "double";
            }

            private ExprResult BuildLogicalBinary(ExprResult left, ExprResult right, string csOp)
            {
                if (left.IsArray || right.IsArray)
                {
                    _owner._markRuntimeUsed();
                    string fn = csOp.Trim() == "&&" ? "ArrayAnd" : "ArrayOr";
                    return new ExprResult { Code = fn + "(" + left.Code + ", " + right.Code + ")", ElementType = "bool", Rank = Math.Max(left.Rank, right.Rank) };
                }
                string lCode = _owner.EnsureBooleanCSharp(left.Code, left);
                string rCode = _owner.EnsureBooleanCSharp(right.Code, right);
                return new ExprResult { Code = lCode + csOp + rCode, ElementType = "bool" };
            }

            private ExprResult BuildBinaryResult(ExprResult left, ExprResult right, string csOp, string elemType)
            {
                return new ExprResult { Code = left.Code + csOp + right.Code, ElementType = elemType };
            }

            private ExprResult BuildArithmeticBinary(ExprResult left, ExprResult right, string op)
            {
                if (left.IsDerivedType || right.IsDerivedType)
                {
                    string opFunc = _context != null ? _context.ResolveOperatorFunction(op) : null;
                    if (!string.IsNullOrEmpty(opFunc))
                    {
                        SubroutineSignature opSig = _context.ResolveSubroutine(opFunc, out ModuleDefinition opOwner)
                            ?? (_owner._resolveSubroutineGlobal != null ? _owner._resolveSubroutineGlobal(opFunc, _context, 2, true) : null);
                        string targetCall = opSig != null && opOwner != null
                            ? _owner._qualifyModuleMember(_context, opOwner, opSig.Name)
                            : (opSig != null ? opSig.Name : opFunc);
                        string retElem = opSig != null && !string.IsNullOrEmpty(opSig.ReturnElementType) ? opSig.ReturnElementType : left.ElementType;
                        return new ExprResult
                        {
                            Code = targetCall + "(" + left.Code + ", " + right.Code + ")",
                            ElementType = retElem,
                            IsDerivedType = opSig != null ? _context.ResolveType(retElem) != null : left.IsDerivedType
                        };
                    }
                }

                if (left.IsArray || right.IsArray)
                {
                    _owner._markRuntimeUsed();
                    string fn = op == "+" ? "ArrayAdd" : (op == "-" ? "ArraySub" : (op == "*" ? "ArrayMul" : "ArrayDiv"));
                    string resType = (left.ElementType == "int" && right.ElementType == "int") ? "int" : "double";
                    return new ExprResult { Code = fn + "(" + left.Code + ", " + right.Code + ")", ElementType = resType, Rank = Math.Max(left.Rank, right.Rank) };
                }

                string elemType;
                if (left.ElementType == "FortranComplex" || right.ElementType == "FortranComplex") elemType = "FortranComplex";
                else if (left.ElementType == "double" || right.ElementType == "double") elemType = "double";
                else if (left.ElementType == "float" || right.ElementType == "float") elemType = "float";
                else elemType = "int";

                return new ExprResult { Code = left.Code + " " + op + " " + right.Code, ElementType = elemType };
            }

            private static string CoerceIntArg(ExprResult r)
            {
                if (r == null) return "0";
                if (r.ElementType == "double" || r.ElementType == "float") return "(int)(" + r.Code + ")";
                if (r.ElementType == "bool") return "(" + r.Code + " ? -1 : 0)";
                return r.Code;
            }

            private ExprResult ParseSubExpr(string rawExpr, string expectedElem)
            {
                return _owner.ParseExpression(rawExpr, _context, expectedElem, _preamble, _allowLambda);
            }

            private List<RawArg> ParseParenArgList()
            {
                Advance(); // consume '('
                var rawArgs = new List<RawArg>();
                if (Peek().Kind == ExprTokenKind.RParen)
                {
                    Advance();
                    return rawArgs;
                }

                var current = new List<ExprToken>();
                int pDepth = 0, bDepth = 0;
                while (!IsAtEnd)
                {
                    ExprToken tok = Advance();
                    if (tok.Kind == ExprTokenKind.LParen || tok.Kind == ExprTokenKind.LArraySlash) pDepth++;
                    else if (tok.Kind == ExprTokenKind.LBracket) bDepth++;
                    else if (tok.Kind == ExprTokenKind.RBracket) bDepth = Math.Max(0, bDepth - 1);
                    else if (tok.Kind == ExprTokenKind.RParen || tok.Kind == ExprTokenKind.RArraySlash)
                    {
                        if (pDepth == 0 && bDepth == 0 && tok.Kind == ExprTokenKind.RParen)
                        {
                            rawArgs.Add(CreateRawArg(current));
                            break;
                        }
                        pDepth = Math.Max(0, pDepth - 1);
                    }
                    else if (tok.Kind == ExprTokenKind.Comma && pDepth == 0 && bDepth == 0)
                    {
                        rawArgs.Add(CreateRawArg(current));
                        current.Clear();
                        continue;
                    }
                    current.Add(tok);
                }
                return rawArgs;
            }

            private static RawArg CreateRawArg(List<ExprToken> toks)
            {
                string full = ReconstructTokens(toks);
                bool hasColon = false;
                int p = 0, b = 0;
                int eqIdx = -1;
                for (int i = 0; i < toks.Count; i++)
                {
                    var k = toks[i].Kind;
                    if (k == ExprTokenKind.LParen || k == ExprTokenKind.LArraySlash) p++;
                    else if (k == ExprTokenKind.RParen || k == ExprTokenKind.RArraySlash) p = Math.Max(0, p - 1);
                    else if (k == ExprTokenKind.LBracket) b++;
                    else if (k == ExprTokenKind.RBracket) b = Math.Max(0, b - 1);
                    else if (p == 0 && b == 0)
                    {
                        if (k == ExprTokenKind.Colon) hasColon = true;
                        else if (k == ExprTokenKind.Assign && eqIdx < 0) eqIdx = i;
                    }
                }

                string kw = null;
                string valText = full;
                if (eqIdx == 1 && toks[0].Kind == ExprTokenKind.Identifier)
                {
                    kw = toks[0].Text;
                    valText = ReconstructTokens(toks.Skip(2));
                }

                return new RawArg { RawText = full, ValueText = valText, KeywordName = kw, HasSliceColon = hasColon };
            }

            private static List<List<ExprToken>> SplitTokenListByTopComma(List<ExprToken> toks)
            {
                var result = new List<List<ExprToken>>();
                if (toks.Count == 0) return result;
                int p = 0, b = 0;
                var cur = new List<ExprToken>();
                foreach (ExprToken t in toks)
                {
                    if (t.Kind == ExprTokenKind.LParen || t.Kind == ExprTokenKind.LArraySlash) p++;
                    else if (t.Kind == ExprTokenKind.RParen || t.Kind == ExprTokenKind.RArraySlash) p = Math.Max(0, p - 1);
                    else if (t.Kind == ExprTokenKind.LBracket) b++;
                    else if (t.Kind == ExprTokenKind.RBracket) b = Math.Max(0, b - 1);
                    else if (t.Kind == ExprTokenKind.Comma && p == 0 && b == 0)
                    {
                        result.Add(cur);
                        cur = new List<ExprToken>();
                        continue;
                    }
                    cur.Add(t);
                }
                result.Add(cur);
                return result;
            }

            private static List<ExprToken> WithEof(List<ExprToken> toks)
            {
                var copy = new List<ExprToken>(toks);
                copy.Add(new ExprToken { Kind = ExprTokenKind.Eof, Text = string.Empty });
                return copy;
            }

            private static string ReconstructTokens(IEnumerable<ExprToken> toks)
            {
                var sb = new StringBuilder();
                foreach (ExprToken t in toks)
                {
                    string piece = !string.IsNullOrEmpty(t.SourceText) ? t.SourceText : (!string.IsNullOrEmpty(t.RawText) ? t.RawText : t.Text);
                    if (t.Kind == ExprTokenKind.String && string.IsNullOrEmpty(t.SourceText))
                        piece = "\"" + (t.RawText ?? string.Empty).Replace("\0", string.Empty).Replace("\"", "\"\"") + "\"";
                    if (sb.Length > 0)
                    {
                        char last = sb[sb.Length - 1];
                        char first = piece.Length > 0 ? piece[0] : ' ';
                        if ((char.IsLetterOrDigit(last) || last == '_') && (char.IsLetterOrDigit(first) || first == '_'))
                            sb.Append(' ');
                    }
                    sb.Append(piece);
                }
                return sb.ToString().Trim();
            }

            private static bool IsRelationalOp(string op)
            {
                switch (op.ToUpperInvariant())
                {
                    case "==":
                    case "/=":
                    case "<":
                    case "<=":
                    case ">":
                    case ">=":
                    case ".EQ.":
                    case ".NE.":
                    case ".LT.":
                    case ".LE.":
                    case ".GT.":
                    case ".GE.":
                        return true;
                    default:
                        return false;
                }
            }

            private static string MapRelationalOp(string op)
            {
                switch (op.ToUpperInvariant())
                {
                    case "==": case ".EQ.": return " == ";
                    case "/=": case ".NE.": return " != ";
                    case "<": case ".LT.": return " < ";
                    case "<=": case ".LE.": return " <= ";
                    case ">": case ".GT.": return " > ";
                    case ">=": case ".GE.": return " >= ";
                    default: return " == ";
                }
            }

            private static string MapArrayRelMethod(string csOp)
            {
                switch (csOp)
                {
                    case " == ": return "ArrayEqMask";
                    case " != ": return "ArrayNeMask";
                    case " < ": return "ArrayLtMask";
                    case " <= ": return "ArrayLeMask";
                    case " > ": return "ArrayGtMask";
                    case " >= ": return "ArrayGeMask";
                    default: return "ArrayEqMask";
                }
            }

            private static string WrapIfNeeded(string code)
            {
                string t = code.Trim();
                if (Regex.IsMatch(t, @"^[@\w\.]+$")) return t;
                if (t.StartsWith("(") && FindMatchingParen(t, 0) == t.Length - 1) return t;
                return "(" + t + ")";
            }
        }

        private sealed class RawArg
        {
            public string RawText { get; set; }
            public string ValueText { get; set; }
            public string KeywordName { get; set; }
            public bool HasSliceColon { get; set; }
        }
    }
}
