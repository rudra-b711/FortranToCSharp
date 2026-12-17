# Fortran to C# Converter — Developer Technical Guide

This guide documents the architecture, conversion pipeline, type/symbol resolution model, expression compiler, runtime library templates, build integration, and extension points of **FortranToCSharp** (`net48`, C# `7.3`).

---

## 1. Repository & Project Layout

- **Solution:** `FortranToCSharp.sln`
- **Project:** `FortranToCSharp\FortranToCSharp.csproj` (`OutputType = WinExe`, `TargetFramework = net48`, `LangVersion = 7.3`, `UseWindowsForms = true`)

| Source File | Role & Key Types |
| :--- | :--- |
| `Program.cs` | Application entry point (`STAThread`, visual styles, launches `MainForm`). |
| `MainForm.cs` | WinForms UI (**Single File / Live Converter** tab, **Batch Folder Converter (Multi-Module)** tab), `UiProgress<T>` FIFO UI marshaling, `RunBatchWork` 2-pass orchestration, `.vfproj` orphan filtering, and shared helper output. |
| `FortranPreprocessor.cs` | `FortranPreprocessor` static pipeline: fixed-form (column 1–72 + column-6 continuation) and free-form (`&`) line assembly, conditional compilation (`!DEC$` / `#if` / `#ifdef`), semicolon splitting, and cycle-guarded `INCLUDE` expansion. |
| `FortranSymbols.cs` | Identifier sanitizer (`FortranIdentifierHelper`), metadata models (`VariableInfo`, `SubroutineSignature`, `DerivedTypeInfo`, `ModuleDefinition`, `CommonBlockInfo`), `.vfproj` indexer (`ProjectMembershipIndex`), and lexical/module scope resolver (`SymbolContext`). |
| `FortranConverter.cs` | Core two-pass engine (`FortranConverter`): Pass 1 pre-scan & cross-module disambiguation, Pass 2 AST-free structural/statement emitter (`MODULE`, `PROGRAM`, `SUBROUTINE`, `FUNCTION`, `ENTRY`, `CONTAINS`, `TYPE`, `COMMON`, `DATA`, `EQUIVALENCE`, control flow, I/O). |
| `FortranExpressionParser.cs` | Tokenizer (`ExprTokenKind`, `ExprToken`), recursive-descent expression parser (`ParserState`), `ExprResult` type/rank tracker, array slicing/constructors, implied-DO, operator overloads, and intrinsics (`TryBuildIntrinsicCall`). |
| `FortranHelperTemplates.cs` | Embedded C# template strings emitted into `FortranRuntime.cs` (`FortranComplex`, `FortranPortLib`, `DualRankArray<T>`, `FortranRuntime`) and `FortranFileIO.cs` (`FortranFileIO`). |
| `ProjectBuildService.cs` | Generates SDK-style `net48` `.csproj` files (`GenerateNet48Csproj`), locates `dotnet.exe` or `MSBuild.exe` via `vswhere.exe`, runs build checks, and writes `CompileReport.txt`. |

---

## 2. End-to-End Architecture

```mermaid
flowchart TD
    In["Input Folder / Single File"] --> Filter{"Batch Mode &\nSkip Orphaned (.vfproj)?"}
    Filter -->|"ProjectMembershipIndex.HasProjects"| Keep["Keep .vfproj-referenced files;\ndelete stale .cs for skipped files"]
    Filter -->|"No .vfproj or Single File"| KeepAll["Keep all discovered Fortran files"]

    Keep --> Pass1
    KeepAll --> Pass1

    subgraph Pass1["Pass 1: Global Symbol & Project Registration"]
        B["BeginBatchRegistration(rootDir)"] --> Reg["For each file: RegisterFile(...)\nPreprocess + PreScanUnits + RegisterModules"]
        Reg --> Fin["FinalizeBatchRegistration()\n- Disambiguate colliding namespaces/classes\n- Canonicalize types & ref-type cycles\n- Precompute emit-safe const flags"]
    end

    Pass1 --> Pass2

    subgraph Pass2["Pass 2: C# 7.3 Emission"]
        Conv["ConvertFile(...)\n- Preprocess (!DEC$/#ifdef, INCLUDE, continuations)\n- Emit modules, derived types, procedures\n- Delegate expressions to FortranExpressionParser"]
        Conv --> Helpers["Emit Shared Helpers\n- FortranCommons.cs (if CommonBlocks)\n- FortranRuntime.cs (Runtime + PortLib + Complex)\n- FortranFileIO.cs (Unit & formatted I/O)"]
    end

    Pass2 --> Build["ProjectBuildService\n- GenerateNet48Csproj (net48, LangVersion 7.3)\n- Run dotnet build / MSBuild.exe\n- Emit CompileReport.txt"]
```

### Batch Mode vs. Single-File Mode

- **Batch Mode (`MainForm.RunBatchWork`):**
  1. Optionally indexes `*.vfproj` via `ProjectMembershipIndex.IndexDirectory(inputDir)` and filters to files where `ContainsFile(f)` is `true` (when at least one `.vfproj` exists).
  2. Calls `converter.BeginBatchRegistration(inputDir)` -> `RegisterFile(...)` per file -> `FinalizeBatchRegistration()`.
  3. Calls `converter.ConvertFile(...)` per file (`emitHelpers = false` for `SharedFilesOnce` / `None`).
  4. Emits `FortranCommons.cs` (if `converter.HasCommonBlocks`), `FortranRuntime.cs` (when `anyUsedRuntime || anyUsedFileIo || successCount > 0` because generated files emit `using static ConvertedFortran.FortranPortLib;`), and `FortranFileIO.cs` (when `anyUsedFileIo || anyUsedRuntime`).
  5. Generates `<Folder>_Converted.csproj` and runs `ProjectBuildService.RunCompileCheck(...)`.
- **Single-File Mode (`FortranConverter.Convert`):** Runs `PreScanUnits` inline on the single source string (`_isBatchMode == false`), optionally embedding `RuntimeClassCode` + `FileIoClassCode` + single-file `COMMON` block classes inside the single `.cs` output.

---

## 3. Component Deep Dive

### 3.1 `FortranPreprocessor` (`FortranPreprocessor.cs`)

Entry point: `Preprocess(string code, bool isFixedForm, string sourceFilePath = null, IEnumerable<string> externalDefines = null, Func<string, string, string> includeResolver = null)`.

1. **Conditional & Directive Filtering (`FilterPreprocessorLines`):**
   - Evaluates `#if`, `#ifdef`, `#ifndef`, `#elif`, `#else`, `#endif`, `#define`, `#undef` as well as Intel Fortran `!DEC$ DEFINE`, `!DEC$ UNDEFINE`, `!DEC$ IF`, `!DEC$ ELSEIF`, `!DEC$ ELSE`, `!DEC$ ENDIF`.
   - External per-project defines (such as `_zbeam`, `_rpsec`, `_swewsec`) extracted from `<Tool Name="VFFortranCompilerTool" PreprocessorDefinitions="..."/>` in `.vfproj` files are seeded into the evaluator (`EvaluatePreprocExpr`).
   - `!DEC$` attribute lines (`ATTRIBUTES`, `FREEFORM`, `FIXEDFORM`, `ALIAS`, etc.) that do not control conditional compilation are converted to `// ...` comments or stripped cleanly.
2. **Form Assembly:**
   - **Fixed-form (`AssembleFixedForm`):** Expands leading tabs (`ExpandFixedFormTab`), treats column-1 `C`, `c`, `*`, or `!` as comments (`// ...`), strips sequence numbers beyond column 72, and joins non-blank/non-zero column-6 continuation lines cleanly across string literals and tokens.
   - **Free-form (`AssembleFreeForm`):** Strips inline `!` comments outside string quotes (`StripInlineComment`), tracks string quote state across `&` continuations (`ScanFreeFormLine`), and joins trailing `&` / leading `&` lines.
3. **Statement Splitting & `INCLUDE` Resolution:**
   - Splits top-level semicolons (`SplitTopLevelSemicolons`) outside quotes.
   - Resolves `INCLUDE 'file'` via `ResolveIncludePath` (searching source directory, ancestor directories, and `.vfproj` `AdditionalIncludeDirectories`) with a cycle-prevention `HashSet<string>` (`includeVisited`).

---

### 3.2 `FortranSymbols` (`FortranSymbols.cs`)

#### Key Models
- **`FortranIdentifierHelper`:** Sanitizes identifiers (`SanitizeIdentifier`), prefixes `_` for leading digits, escapes all C# contextual/reserved keywords with `@` (`IsKeyword`), and keeps type/namespace names valid without leading `@` (`SanitizeTypeOrNamespaceName`).
- **`VariableInfo`:** Tracks `RawName`, `Name`, `CSharpType`, `CharLength`, `CharLengthExpr`, `IsAssumedCharLength`, `IsDerivedType`, `IsComplex`, `IsArray`, `IsAllocatable`, `IsPointer`, `IsOptional`, `IsSave`, `IsConst`, `IsEmitConst`, `IsExternal`, `IsProcedurePointer`, `ProcedureInterfaceName`, `IsPublic`, `IsPrivate`, `IsCommon`, `CommonClassName`, `Dimensions`, `AltDimensions`, `IsDualRank`, and `InitialValue`.
  - `GetPassModifier()` chooses `""`, `"out"`, or `"ref"` based on `Intent`, array/allocatable/pointer/external flags.
- **`SubroutineSignature` / `SubroutineParameter`:** Stores procedure metadata (`IsFunction`, `ReturnType`, `ReturnElementType`, `IsReturnArray`, `ReturnRank`, `Parameters`, `OwnerModule`, `OwnerNamespace`, `OwnerClass`, `SourceFilePath`).
- **`DerivedTypeInfo`:** Stores inheritance (`ParentTypeName`), fields, `TypeBoundProcedures`, `GenericTypeBound`, `OperatorTypeBound`, and `IsReferenceType` (automatically promoted from `struct` to `class` for allocatable/pointer/cyclic-reference derived types so C# value-type cycles `CS0523` never occur).
- **`ProjectMembershipIndex`:** Scans `*.vfproj` files:
  - `_fileToProjects` and `_vfprojCount` (`HasProjects`, `ContainsFile`).
  - `_projectDefines` (`GetDefinesForFile`, applied only when a file belongs to a single unambiguous `.vfproj` or resolved cleanly).
  - `ShareProject(fileA, fileB)` (used to prefer co-located procedures within the same `.vfproj` when multiple EDS projects define a subroutine with the same name).
  - `ComputeUniqueNamespace(...)` (assigns `ConvertedFortran.<Folder>` sub-namespaces when duplicate module or file class names would collide in the merged C# assembly).
- **`SymbolContext`:** Encapsulates visibility within a module or procedure (`LocalVars`, `ModuleVars`, `CommonVars`, `Types`, `VisibleSubroutines`, `GenericInterfaces`, `GenericOperators`, `AbstractInterfaces`, `SymbolAliases` for `USE M, only: local => remote`, `FormatLabels`, `VisibleVarOwners`, `VisibleSubroutineOwners`, `VisibleTypeOwners`, `VisibleGenericOwners`, and `ReferencedExternalModules`/`ReferencedExternalClasses` for generating minimal `using static` directives).

---

### 3.3 `FortranConverter` (`FortranConverter.cs`)

#### Configuration Properties
- `MapRealToFloat` (`bool`, default `false`): Maps unspecified `REAL` to `float` instead of `double` (explicit `REAL(8)` / `REAL*8` / `DOUBLE PRECISION` always map to `double`).
- `RewriteInteropPointers` (`bool`, default `true`): Rewrites `ISO_C_BINDING` `c_ptr` / `c_loc` / `c_f_pointer` idioms into managed C# variables and parameters.
- `UsedRuntimeHelpers`, `UsedFileIoHelpers`, `HasCommonBlocks`: Track which helper files must be emitted after Pass 2.

#### Pass 1: Pre-Scan & Normalization
1. **`RegisterFile` -> `PreScanUnits`:**
   - Identifies `MODULE`, `PROGRAM`, top-level `SUBROUTINE`, and `FUNCTION` blocks.
   - Records `USE` graphs, derived types, `INTERFACE` / `ABSTRACT INTERFACE` / `OPERATOR(...)` blocks (`ScanInterfaceBlocks`), variable declarations (`ScanSpecifications` with `isModuleScope` tracking default `PRIVATE`/`PUBLIC`), subroutine/function signatures, `ENTRY` points (`RegisterEntrySignatures`), and `COMMON` blocks.
   - Built-in vendor and standard modules (`BuiltInSystemModules`: `DFLIB`, `DFPORT`, `DFNLS`, `IFPORT`, `IFCORE`, `IFQWIN`, `IFWIN`, `DFWIN`, `PORTLIB`, `OMP_LIB`, `ISO_C_BINDING`, `ISO_FORTRAN_ENV`, `IEEE_ARITHMETIC`, `KERNEL32`, `USER32`, `IMSL`, `NUMERICAL_LIBRARIES`, `MKL95_BLAS`, `MKL95_LAPACK`) are recognized and mapped onto `FortranPortLib` (`SeedBuiltInPortTypesAndProcs`).
2. **`FinalizeBatchRegistration`:**
   - Assigns namespaces (`ConvertedFortran` when unique, `ComputeUniqueNamespace` when colliding).
   - Renames module classes colliding with their own members (`EnsureModuleClassNameDoesNotCollideWithMembers` appends `_Mod`).
   - Resolves parent-namespace vs. child-class name collisions (e.g., a class named `Bar` in namespace `ConvertedFortran.Foo` vs. sub-namespace `ConvertedFortran.Foo.Bar`).
   - Runs `CanonicalizeAllPreScannedTypes`, promotes cyclic derived types (`IsCyclicDerivedType`), and runs `PrecomputeModuleConstFlags` (`ConstAllowedBuiltins` / `IsConstantCSharpExpression`) so `PARAMETER` constants that reference runtime functions emit `static readonly` while pure compile-time constants emit `const` (allowing `switch`/`case` labels and array sizes).

#### Pass 2: C# Emission Details
- **Declarations (`TryParseFunctionHeader`, `TryParseDeclaration`, `ParseAsteriskKindSpec`, `ParseCharacterLength`):**
  - Handles F77 (`CHARACTER*40`, `CHARACTER*len_var`, `CHARACTER*(*)` via shared `ParseAsteriskKindSpec`, `RECORD /name/`, `STRUCTURE`) and F90+ (`CHARACTER(len=...)`, `TYPE(...)`, `CLASS(...)`, `PROCEDURE(iface)`, `DIMENSION`, `PARAMETER`, `ALLOCATABLE`, `OPTIONAL`, `INTENT`, `SAVE`, inline `/init/`).
- **Declaration Ordering & Shadowing:**
  - `PruneForwardDeclaredExternalFuncs` strips redundant local scalar/string declarations that merely declare an external function's return type.
  - `EmitProcedureBody` emits scalar `IsConst` locals before runtime-sized locals/return arrays (`CS0841` prevention).
  - `CONTAINS` nested subroutines/functions (`RegisterInternalProcedures`) become C# 7.3 local functions; `ref`/`out` enclosing parameters accessed by nested procedures are automatically copied via `_arg_<name>` wrapper locals + `try { ... } finally { _arg_<name> = <name>; }` because C# 7.3 local functions cannot capture `ref`/`out` parameters (`CS1628`).
- **Control Flow & Storage Semantics (`EmitExecutableLines`):**
  - Supports labeled `DO <label>`, `DO WHILE`, infinite `DO`, `EXIT`/`CYCLE` (including named loop constructs via `BlockFrame`), `SELECT CASE` (including string `FortranStringEquals` / `switch` and IVF logical `-1:0`), `WHERE` / `ELSEWHERE` (`TryEmitWhereStatement`), computed `GOTO`, arithmetic `IF`, alternate returns (`*label` -> `LastAltReturn`), `ENTRY` points (`EmitProcedureWithEntries` wrapper methods delegating to a shared entry switch/jump implementation), `EQUIVALENCE` aliasing, and `DATA` array/repeat-count initializers.
- **Calls & Sequence Association (`BuildCallStatements`):**
  - Matches keyword and positional arguments, synthesizes missing `OPTIONAL` args + `_has_<param>` flags, binds type-bound methods and procedure-pointer fields (`test%proc_ptr(...)`), resolves overloaded generic interfaces (`PickBestGenericOverload`) and multi-candidate global routines (`ResolveGlobalOrImportedSubroutine`), and generates sequence-association adapters (`SeqTo1D<T>`, `SeqSliceFrom<T>`, `SeqSliceBack<T>`) when passing slices, N-D element offsets (`arr(i,j)`), or scalars to assumed-size 1D dummy arrays.

---

### 3.4 `FortranExpressionParser` (`FortranExpressionParser.cs`)

Converts any Fortran RHS, LHS target, condition, or format expression into typed C# using an `ExprResult`:

1. **Tokenizer (`Tokenize`):** Emits `ExprToken` items typed by `ExprTokenKind` (`Identifier`, `Number`, `String`, `Bool`, `Operator`, `LParen`/`RParen`, `LBracket`/`RBracket`, `LArraySlash`/`RArraySlash` for `(/.../)`, `Comma`, `Colon`, `DoubleColon`, `Percent`, `Assign`, `Arrow`). Recognizes Fortran `D`/`E` scientific exponents, BOZ hex/octal/binary constants (`Z'FF'` via `ConvertBozToCSharpIntLiteral`), relational forms (`.EQ.`/`==`, `.NE.`/`/=`, `.LT.`, `.LE.`, `.GT.`, `.GE.`), and custom dotted operators (`.epsGT.`, etc.).
2. **Precedence Climbing (`ParserState`):**
   `ParseEquiv` (`.EQV.`, `.NEQV.`, `.XOR.`) -> `ParseOr` (`.OR.`) -> `ParseAnd` (`.AND.`) -> `ParseNot` (`.NOT.`) -> `ParseRelational` (standard + custom dotted ops + string comparison) -> `ParseConcat` (`//` including operator overloads) -> `ParseAdd` (`+`, `-`) -> `ParseMul` (`*`, `/`) -> `ParsePower` (`**`) -> `ParseUnary` (`+`, `-`) -> `ParsePostfix` (`%` member access, indexing, substrings, array slices) -> `ParsePrimary` (literals, array constructors, implied-DO, structure constructors, intrinsics, function calls).
3. **Key Expression Translations:**
   - **Zero-based index translation:** `AdjustIndexToZeroBased` accounts for non-1 lower bounds (`Dimension.LowerBound`).
   - **Array slicing & member projections:** `TryParseSliceAssignment`, `BuildNDSliceRead`, `BuildNDSliceAssignment`, and `Array.ConvertAll` / loops for derived-type array projections such as `arr(:)%field = val`.
   - **Inline `ref`/`out` temporaries:** When a Fortran function inside an expression requires temporary conversions or array copy-back (`postCopyBacks`), `BuildResolvedFunctionCall` emits `preamble` statements when safe or wraps in `((Func<T>)(() => { ... }))()`.
   - **Intrinsics (`TryBuildIntrinsicCall`):** Implements math (`ABS`, `SQRT`, `SIN`/`COS`/`TAN`/`ASIN`/`ACOS`/`ATAN`/`ATAN2`, `ASINH`/`ACOSH`/`ATANH`, `DCOSD`/`DSIND`/`DATAND`, `EXP`, `LOG`/`LOG10`, `MOD`/`MODULO`, `SIGN`, `MIN`/`MAX`, `NINT`/`ANINT`/`INT`/`FLOOR`/`CEILING`/`DBLE`/`REAL`/`CMPLX`), bit ops (`BTEST`, `IBSET`, `IBCLR`, `IAND`, `IOR`, `IEOR`, `ISHFT`, `ISHFTC`, `IANY`), strings (`LEN`, `LEN_TRIM`, `TRIM`, `ADJUSTL`, `ADJUSTR`, `INDEX`, `RINDEX`, `LNBLNK`, `SCAN`, `VERIFY`, `CHAR`, `ACHAR`, `ICHAR`, `IACHAR`, `REPEAT`), array ops (`SUM`, `PRODUCT`, `MAXVAL`, `MINVAL`, `MAXLOC`, `MINLOC`, `FINDLOC`, `ANY`, `ALL`, `COUNT`, `DOT_PRODUCT`, `MATMUL`, `TRANSPOSE`, `RESHAPE`, `CSHIFT`, `EOSHIFT`, `PACK`, `MERGE`, `SIZE`, `LBOUND`, `UBOUND`, `SHAPE`, `ALLOCATED`, `ASSOCIATED`, `TRANSFER`), and numeric inquiries (`HUGE`, `TINY`, `EPSILON`, `RANGE`).

---

### 3.5 Runtime & I/O Templates (`FortranHelperTemplates.cs`)

All generated code relies purely on `.NET Framework 4.8` BCL types (zero external NuGet dependencies):

- **`FortranComplex`:** Value type supporting arithmetic (`+`, `-`, `*`, `/`, unary `-`), `Abs`, `Sqrt`, `Conjugate`, and `Real`/`Double`/`Complex` interop.
- **`FortranPortLib`:** Emulates Intel/Compaq Fortran (`IFPORT`/`DFLIB`/`DFPORT`/`DFNLS`/`ISO_FORTRAN_ENV`/`IMSL`/`MKL95`) constants (`error_unit`, `output_unit`, `input_unit`, `real64`, etc.), OS/env calls (`GETARG`, `IARGC`, `GETENV`, `GETCWD`, `CHANGEDIRQQ`, `GETDRIVEDIRQQ`, `FULLPATHQQ`, `SPLITPATHQQ`, `FINDFILEQQ`, `STAT`, `SIGNALQQ`, `SYSTEM`, `SLEEP`, `DATE_AND_TIME`, `DATE_TIME`, `CHRONO`, `TIMEF`, `RTC`), string/bit helpers (`LNBLNK`, `RINDEX`, `BTEST`, `IBSET`, `IBCLR`, `LOC`), and column-major double-precision linear algebra (`DLANGE`, `DNR2RR`, `DGEMM`, `DMRRRR`, `DMXTYF`, `DMXYTF`, `DGESV`, `DLSLRG`, `DPOTRF`, `DPOTRI`).
- **`DualRankArray<T>`:** Wrapper used when an `EQUIVALENCE` or dummy assumption requires both 1D and 2D views over contiguous storage.
- **`FortranRuntime`:** Whole-array elementwise math (`ArrayAdd`, `ArraySub`, `ArrayMul`, `ArrayDiv`, `ArrayAbs`, `ArrayNeg`, `ArrayMap`), relational mask builders (`ArrayEqMask`..`ArrayGeMask`), reductions (`ArraySum`, `ArrayMax`, `ArrayMin`, `ArrayMaxLoc`, `ArrayMinLoc`, `ArrayFindLoc`, `ArrayAny`, `ArrayAll`, `ArrayCount`, `DotProduct`, `MatMul`, `Transpose`), shape/sequence helpers (`Reshape1D`/`2D`/`3D`, `SeqTo1D`/`SeqFrom1D`, `SeqSliceFrom`/`SeqSliceBack`, `Slice1D`..`Slice4D`, `SetSlice1D`..`SetSlice4D`, `GetIndexedSlice1D`, `SetIndexedSlice1D`, `ConcatArrays`, `ArrayCShift`, `ArrayEOShift`, `ArrayPack`), string utilities (`AssignFixedString`, `SetSubstring`, `GetSubstring`, `FortranStringEquals`, `FortranTransfer`, `FortranCharToInt`), and alternate-return slot (`LastAltReturn`).
- **`FortranFileIO`:** Manages unit streams (`UnitStream`: `StreamReader`/`StreamWriter`, `BinaryReader`/`BinaryWriter`, `FileStream`) supporting `OpenUnit`, `CloseUnit`, `ReadLineFromUnit`, `ReadTokensFromUnit`, `WriteLineToUnit`, `WriteFormattedToUnit`, `WriteFormattedInlineToUnit`, `FormatFortranRecord` (edit descriptors `A`, `I`, `F`, `E`/`ES`/`D`/`G`, `L`, `X`, `T`, `/`, repeat counts, `$`), internal string/array-of-string writes, direct-access / unformatted records, `RewindUnit`, `FlushUnit`, `IsUnitOpened`, `IsFileOpened`, `GetFileSize`, and `IsEof`.

---

### 3.6 `ProjectBuildService` (`ProjectBuildService.cs`)

1. **`GenerateNet48Csproj(outputDir, projectName)`:** Emits an SDK-style `.csproj` (`Microsoft.NET.Sdk`) targeting `net48` with `<OutputType>Library</OutputType>`, `<LangVersion>7.3</LangVersion>`, `<RootNamespace>ConvertedFortran</RootNamespace>`, and `<Deterministic>true</Deterministic>`.
2. **`TryResolveBuildTool`:** Prefers `dotnet.exe` (`dotnet build "<csproj>" --nologo -v minimal /p:UseSharedCompilation=false`), falling back to `vswhere.exe` (`-latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) running `/nologo /v:minimal /t:Restore;Rebuild`.
3. **`RunCompileCheck` & `WriteCompileReport`:** Parses compiler diagnostics matching `CompilerDiagnosticRegex` (`<file>(<line>,<col>): <error|warning> <code>: <msg>`), deduplicates, counts errors by compiler code and by file, and writes `CompileReport.txt`.

---

## 4. Extending & Maintaining the Converter

### Adding a New Fortran Intrinsic Function
1. Add the uppercase intrinsic case in `FortranExpressionParser.TryBuildIntrinsicCall` (around line `2319`) and parse positional/keyword arguments via `getArg(index, "KEY")`.
2. Return an `ExprResult` with accurate `ElementType`, `Rank`, and `_owner._markRuntimeUsed()` if it emits a `FortranRuntime` call.
3. If a runtime helper is needed, implement it in `FortranHelperTemplates.RuntimeClassCode` (`FortranRuntime` or `FortranPortLib`) with explicit `System.*` qualification (because standalone `FortranRuntime.cs` imports only `using System;`).

### Adding a Built-In Library Procedure or Intrinsic Subroutine
1. For intrinsic subroutines (`CALL foo(...)`), add a handler to `_intrinsicSubroutines` in the `FortranConverter()` constructor (line `101`).
2. For Intel/IMSL library routines imported via `USE`, add the module name to `BuiltInSystemModules` (`FortranConverter.cs:22`), implement the C# method on `FortranPortLib` (`FortranHelperTemplates.cs:68`), and seed its exact `SubroutineSignature` (`OwnerClass = "FortranPortLib"`) in `SeedBuiltInPortTypesAndProcs`.

### Important Build & Runtime Invariants
- **Strict BCL-only runtime:** Everything inside `FortranHelperTemplates.cs` must compile cleanly under `.NET Framework 4.8` (`C# 7.3`) without external packages; avoid `ValueTuple` syntax or C# 8+ features (`switch` expressions, ranges `^1`, nullable reference types).
- **Standalone helper `using` scopes:** `BuildStandaloneRuntimeFile()` (`FortranHelperTemplates.cs:2748`) emits only `using System;` at top of `FortranRuntime.cs` — qualify `System.IO.*`, `System.Globalization.*`, and `System.Threading.*` explicitly inside `RuntimeClassCode`.
- **Constant declaration ordering:** Inside methods, `const` locals must always precede any dynamic/array/fixed-string locals whose sizes reference those constants (`CS0841`).
- **Automated MSBuild testing when the WinForms GUI is running:** An open `FortranToCSharp.exe` process locks `bin\Debug\net48\FortranToCSharp.exe`. Either close the GUI first or pass `/p:OutDir=<temp_dir>\` when running automated MSBuild builds.
