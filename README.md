# How to Use the Fortran to C# Converter Utility

The **Fortran to C# (.NET Framework 4.8) Converter** translates legacy and modern Fortran source code (`.f`, `.for`, `.f90`, `.f95`, `.f03`, `.f08`) into compilable C# `7.3` targeting `.NET Framework 4.8` (`net48`), including multi-module scientific, structural/civil engineering, matrix/BLAS/LAPACK, and file-I/O codebases.

---

## Table of Contents

1. [Prerequisites & Building](#1-prerequisites--building)
2. [Choosing a Mode: Single File vs. Batch Folder](#2-choosing-a-mode-single-file-vs-batch-folder)
3. [Single File / Live Converter Guide](#3-single-file--live-converter-guide)
4. [Batch Folder Converter Guide (Recommended for Projects)](#4-batch-folder-converter-guide-recommended-for-projects)
5. [Option Reference](#5-option-reference)
6. [Understanding Generated Files & Compile Reports](#6-understanding-generated-files--compile-reports)
7. [Troubleshooting & Best Practices](#7-troubleshooting--best-practices)

---

## 1. Prerequisites & Building

- **Operating System:** Windows with **.NET Framework 4.8** Developer Pack / SDK installed.
- **Automated Compile Check (optional, used in Batch mode):** Either the `.NET` CLI (`dotnet.exe` on `PATH`) or Visual Studio **MSBuild** (auto-discovered via `vswhere.exe`).
- **Launching the utility:**
  1. Open `FortranToCSharp.sln` in Visual Studio and press **F5** (or **Ctrl+F5**), **or** build from a Developer Command Prompt / PowerShell:
     ```powershell
     MSBuild.exe FortranToCSharp.sln /t:Build /p:Configuration=Debug
     ```
  2. Run `FortranToCSharp\bin\Debug\net48\FortranToCSharp.exe`.

---

## 2. Choosing a Mode: Single File vs. Batch Folder

| Use Case | Recommended Tab | Why |
| :--- | :--- | :--- |
| Quick snippet, standalone `.f`/`.f90`, or inspecting how a specific construct translates | **Single File / Live Converter** | Instant side-by-side conversion in memory with clipboard copy and single `.cs` export. |
| Real projects with multiple files, `MODULE` / `USE` imports, derived types, `COMMON` blocks, or `.vfproj` solutions | **Batch Folder Converter (Multi-Module)** | Runs a **2-pass cross-module scan**, resolves external signatures/types across files, emits shared helpers + `.csproj`, and runs an automated compile check. |

---

## 3. Single File / Live Converter Guide

![Single File Live Converter tab showing free-form Fortran module converted to C#](<img width="1240" height="780" alt="image" src="https://github.com/user-attachments/assets/bbd1c448-5bd8-45f9-b16c-f03d6b43b7dd" />
)

### Step-by-Step

1. **Load Fortran source** using any of three ways:
   - Click **Open Fortran File...** and pick any `.f90`, `.f95`, `.f`, `.for`, `.f03`, or `.f08` file.
   - **Drag and drop** a Fortran file directly onto the left **Fortran Source** pane.
   - **Paste** Fortran code directly into the left pane.
   > Opening or dropping a file automatically sets **Fallback Class** from the filename, checks **Fixed-form (.f / .for)** if the extension is `.f` or `.for`, and runs conversion immediately.
2. **Verify options in the top toolbar:**
   - **Fallback Class:** Class name generated if the snippet contains top-level routines without an enclosing `MODULE` or named `PROGRAM`.
   - **Fixed-form (.f / .for):** Check this for Fortran 77 / column-formatted sources (`C` / `*` / `!` comments in column 1, column-6 continuation characters, and 72-column line width).
   - **Include Runtime/IO Helpers:** Embeds `FortranRuntime`, `FortranPortLib`, and `FortranFileIO` directly inside the generated `.cs` file when enabled. Uncheck this if you want only the converted module/class code cleanly or already have helper files in your target project.
   - **Map REAL to float (32-bit):** Leave unchecked to map default `REAL` to `double` (recommended for precision); check it if you need exact 32-bit `float` storage for default `REAL` (`REAL(8)` / `DOUBLE PRECISION` always map to `double`).
   - **Rewrite c_ptr / c_f_pointer:** Automatically converts Fortran `ISO_C_BINDING` C pointer boilerplate into managed C# variables/parameters.
3. Click **Convert to C#** whenever you edit or paste code.
4. Click **Copy C#** to copy the converted code, or **Save .cs As...** to export it.
   - **Tip:** Press **Ctrl+A** inside either text pane (or the Batch log) to select all text.

### Fixed-Form Fortran 77 & 32-Bit `float` Example

When converting fixed-form legacy `.f` / `.for` routines with `C` comments in column 1 and continuation symbols in column 6, enable **Fixed-form (.f / .for)**:

![Single File Live Converter with Fixed-form Fortran 77 and Map REAL to float enabled](<img width="1240" height="780" alt="image" src="https://github.com/user-attachments/assets/ec3a3200-6bf8-4a2b-93ce-07de691c53ac" />
)

---

## 4. Batch Folder Converter Guide (Recommended for Projects)

Switch to the **Batch Folder Converter (Multi-Module)** tab when converting a folder or multi-project Fortran repository.

![Batch Folder Converter tab configured before running conversion](<img width="1240" height="780" alt="image" src="https://github.com/user-attachments/assets/895fa210-4120-4998-ae28-2368e45d4420" />
)

### Step-by-Step

1. **Select Input Folder:** Click **Browse...** next to **Input Folder** and choose the root directory containing your Fortran source files (and `.vfproj` files if present).
   - Selecting an input folder automatically populates **Output Folder** as `<InputFolder>\ConvertedCSharp` if it is currently empty.
2. **Choose Output Folder (optional):** Edit or browse to a different destination folder if you do not want converted output inside `<InputFolder>\ConvertedCSharp`.
3. **Configure Options:**
   - Leave **Generate .NET 4.8 .csproj** and **Run C# compile check after conversion** checked to get an immediately buildable C# project and a full diagnostic report (`CompileReport.txt`).
   - Leave **Include subfolders** checked for multi-directory repositories.
   - Leave **Skip orphaned files not in .vfproj** checked if your repository contains Visual Fortran `.vfproj` files alongside old backups or unused draft `.f`/`.f90` files.
   - Keep **Helpers** set to **`Shared files once (recommended)`** whenever generating a `.csproj` (avoid `Embed in each .cs file` in multi-file builds so helper classes are not duplicated across files).
4. Click **Convert Folder (2-Pass Cross-Module)**.
5. Watch progress in the log and progress bar. Once finished:
   - Click **Open Compile Report** to open `CompileReport.txt` and review build status, error codes, and warnings.
   - Click **Open Output Folder** to open the generated `.cs` files and `.csproj` in Windows Explorer.

![Batch Folder Converter tab showing a completed 2-pass conversion and 0-error dotnet build](<img width="1240" height="780" alt="image" src="https://github.com/user-attachments/assets/57111bcc-8b62-46c4-9fab-e96e415b1acb" />
)

---

## 5. Option Reference

### Helpers Modes (Batch Tab)

| Mode | Behavior | When to Use |
| :--- | :--- | :--- |
| **Shared files once (recommended)** | Emits `FortranRuntime.cs` (including `FortranPortLib`), `FortranFileIO.cs`, and `FortranCommons.cs` (if `COMMON` blocks exist) once at the root of the output folder, keeping converted `.cs` files clean. | Nearly all multi-file projects and whenever **Generate .NET 4.8 .csproj** is checked. |
| **Embed in each .cs file** | Embeds required helper classes inside every converted `.cs` file. | Only when copying individual `.cs` files independently (not recommended with a shared `.csproj`). |
| **None (already in project)** | Skips emitting any helper classes. | Re-converting modules into a C# project that already provides its own `FortranRuntime.cs` / `FortranFileIO.cs`. |

### Project Filtering & Precision Flags

| Checkbox | Default | Effect |
| :--- | :--- | :--- |
| **Include subfolders** | Checked | Recursively discovers Fortran files across subdirectories (always excluding the target output folder). |
| **Skip orphaned files not in .vfproj** | Checked | Indexes any `*.vfproj` files under **Input Folder**. If at least one `.vfproj` is found, only Fortran files referenced by those projects are converted, and any stale `.cs` files previously generated for skipped files are removed from **Output Folder**. If no `.vfproj` files exist, all discovered Fortran files are converted. |
| **Generate .NET 4.8 .csproj** | Checked | Creates `<InputFolderName>_Converted.csproj` (`net48`, `Library`, `LangVersion 7.3`, `Deterministic` build). |
| **Run C# compile check after conversion** | Checked | Runs `dotnet build` (or Visual Studio `MSBuild.exe` fallback) against the generated `.csproj` and generates `CompileReport.txt`. |
| **Map REAL to float (32-bit)** | Unchecked | Unchecked maps unparameterized `REAL` to `double` (safer numerical stability for matrix solves and structural calculations). Checked maps unparameterized `REAL` to `float`. |
| **Rewrite c_ptr / c_f_pointer to managed types** | Checked | Replaces `ISO_C_BINDING` C pointers (`c_loc`, `c_f_pointer`, `type(c_ptr)`) with managed C# objects/arrays/references. |

---

## 6. Understanding Generated Files & Compile Reports

After a Batch conversion using **Shared files once (recommended)** and **.csproj generation**, your output folder contains:

```text
ConvertedCSharp\
├── <InputFolderName>_Converted.csproj   # SDK-style net48 Class Library targeting C# 7.3
├── CompileReport.txt                    # Full build status, error summary by code & file, warnings, raw log
├── FortranRuntime.cs                    # FortranRuntime array/math/string helpers + FortranPortLib (IFPORT/BLAS/LAPACK)
├── FortranFileIO.cs                     # Unit-based file & internal formatted/unformatted I/O runtime
├── FortranCommons.cs                    # Generated shared classes for COMMON /blockName/ variables (if any)
└── <Subfolders>\*.cs                    # Converted C# files preserving the input directory tree
```

### Reading the Batch Log Prefixes

- `[Filter]` — Shows `.vfproj` filtering results (how many active project files were kept vs. orphaned files skipped).
- `Pass 1` / `[Scan]` — Pre-scans every file to build cross-module tables (`MODULE` members, derived types, interfaces, `COMMON` blocks, `.vfproj` `!DEC$` defines).
- `Pass 2` / `[OK]` — Emits C# files using full cross-file symbol resolution.
- `[Shared]` — Writes `FortranCommons.cs`, `FortranRuntime.cs`, and `FortranFileIO.cs`.
- `[Project]` — Generates `<Name>_Converted.csproj`.
- `[BUILD OK]` / `[BUILD FAILED]` — Summarizes C# compilation errors/warnings and saves detailed diagnostics to `CompileReport.txt`.

---

## 7. Troubleshooting & Best Practices

1. **Unresolved module/subroutine calls in Single File mode:**
   - Single File mode sees only the text inside that one editor pane. If the file `USE`s modules or calls external subroutines defined in other files, use the **Batch Folder Converter** tab so Pass 1 registers all project modules and signatures.
2. **Legacy `.f` / `.for` files produce syntax or comment errors:**
   - Ensure **Fixed-form (.f / .for)** is checked on the Single File tab. (In Batch mode, `.f` and `.for` files are automatically treated as fixed-form.)
3. **Numerical precision differences vs. legacy 32-bit Fortran builds:**
   - If downstream formulas rely on 32-bit `REAL` rounding or interface with `Single` parameters, toggle **Map REAL to float (32-bit)**. For maximum precision in matrix inversions/solvers, keep it unchecked (`double`).
4. **Build errors from old/backup Fortran files in large repositories:**
   - Ensure **Skip orphaned files not in .vfproj** is checked so unused backups, broken drafts, or duplicate files outside `.vfproj` builds are excluded automatically.
5. **Re-building `FortranToCSharp.exe` while the UI is open:**
   - Close any open `FortranToCSharp` window before rebuilding `FortranToCSharp.sln` in Visual Studio or MSBuild so `bin\Debug\net48\FortranToCSharp.exe` is not locked.
