using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FortranToCSharp
{
    public class MainForm : Form
    {
        private static readonly string[] FortranExtensions = { ".f", ".for", ".f90", ".f95", ".f03", ".f08" };

        private sealed class BatchProgress
        {
            public int Current { get; set; }
            public int Total { get; set; }
            public string Message { get; set; }
        }

        private sealed class UiProgress<T> : IProgress<T>
        {
            private readonly Control _control;
            private readonly Action<T> _handler;
            public UiProgress(Control control, Action<T> handler) { _control = control; _handler = handler; }
            public void Report(T value)
            {
                if (_control.IsDisposed || !_control.IsHandleCreated) return;
                if (_control.InvokeRequired) _control.BeginInvoke((Action)(() => _handler(value)));
                else _handler(value);
            }
        }

        private sealed class BatchRunResult
        {
            public int ConvertedCount { get; set; }
            public CompileCheckResult CompileResult { get; set; }
        }

        /*
        
        Instead of a single embed checkbox, this adds a Helpers dropdown on the Batch tab with three modes:
        
        Shared files once (recommended): Writes FortranRuntime.cs and FortranFileIO.cs once at the root of the output folder, and keeps all converted module .cs files clean (emitHelpers: false).
        Embed in each .cs file: Keeps the old self-contained single-file behaviour.
        None (already in project): Skips emitting helper classes if your target Visual Studio project already contains them.
         
        */
        private enum BatchHelperMode
        {
            SharedFilesOnce = 0,
            EmbedInEachFile = 1,
            None = 2
        }

        // Single-file tab controls
        private SplitContainer _splitContainer;
        private TextBox _txtFortran;
        private TextBox _txtCSharp;
        private TextBox _txtClassName;
        private CheckBox _chkFixedForm;
        private CheckBox _chkSingleEmitHelpers;
        private CheckBox _chkSingleRealAsFloat;
        private CheckBox _chkSingleRewriteInterop;
        private string _currentSourcePath;

        // Batch tab controls
        private TextBox _txtInputFolder;
        private TextBox _txtOutputFolder;
        private CheckBox _chkRecursive;
        private CheckBox _chkSkipOrphanedFiles;
        private ComboBox _cmbBatchHelperMode;
        private CheckBox _chkBatchRealAsFloat;
        private CheckBox _chkBatchRewriteInterop;
        private Button _btnRunBatch;
        private Button _btnOpenOutput;
        private ProgressBar _progressBar;
        private TextBox _txtBatchLog;
        private CheckBox _chkGenerateCsproj;
        private CheckBox _chkRunCompileCheck;
        private Button _btnOpenReport;
        private string _lastCompileReportPath;

        // Status bar
        private ToolStripStatusLabel _lblStatus;

        public MainForm()
        {
            Text = "Fortran to C# (.NET Framework 4.8) Converter";
            Size = new Size(1220, 760);
            MinimumSize = new Size(920, 600);
            StartPosition = FormStartPosition.CenterScreen;

            BuildUI();

            Shown += (s, e) =>
            {
                if (_splitContainer != null && _splitContainer.Width > 450)
                {
                    _splitContainer.Panel1MinSize = 200;
                    _splitContainer.Panel2MinSize = 200;
                    _splitContainer.SplitterDistance = _splitContainer.Width / 2;
                }
            };
        }

        private void BuildUI()
        {
            var tabs = new TabControl { Dock = DockStyle.Fill };

            var tabSingle = new TabPage("Single File / Live Converter");
            BuildSingleFileTab(tabSingle);
            tabs.TabPages.Add(tabSingle);

            var tabBatch = new TabPage("Batch Folder Converter (Multi-Module)");
            BuildBatchTab(tabBatch);
            tabs.TabPages.Add(tabBatch);

            var statusStrip = new StatusStrip();
            _lblStatus = new ToolStripStatusLabel("Ready. Open or drag-and-drop a Fortran file, or switch to Batch Folder Converter.");
            statusStrip.Items.Add(_lblStatus);

            Controls.Add(tabs);
            Controls.Add(statusStrip);
        }

        private void BuildSingleFileTab(TabPage page)
        {
            var topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(8, 6, 8, 6),
                WrapContents = true
            };

            var btnOpen = new Button { Text = "Open Fortran File...", AutoSize = true, Height = 28 };
            btnOpen.Click += OnOpenSingleFile;

            var btnConvert = new Button
            {
                Text = "Convert to C#",
                AutoSize = true,
                Height = 28,
                Font = new Font(Font, FontStyle.Bold)
            };
            btnConvert.Click += OnConvertSingle;

            var btnSave = new Button { Text = "Save .cs As...", AutoSize = true, Height = 28 };
            btnSave.Click += OnSaveSingleCSharp;

            var btnCopy = new Button { Text = "Copy C#", AutoSize = true, Height = 28 };
            btnCopy.Click += OnCopyCSharp;

            var lblClass = new Label
            {
                Text = "Fallback Class:",
                AutoSize = true,
                Margin = new Padding(12, 7, 4, 0)
            };

            _txtClassName = new TextBox
            {
                Text = "ConvertedProgram",
                Width = 150,
                Margin = new Padding(0, 4, 10, 0)
            };

            _chkFixedForm = new CheckBox
            {
                Text = "Fixed-form (.f / .for)",
                AutoSize = true,
                Margin = new Padding(4, 6, 10, 0)
            };

            _chkSingleEmitHelpers = new CheckBox
            {
                Text = "Include Runtime/IO Helpers",
                Checked = true,
                AutoSize = true,
                Margin = new Padding(4, 6, 10, 0)
            };

            _chkSingleRealAsFloat = new CheckBox
            {
                Text = "Map REAL to float (32-bit)",
                Checked = false,
                AutoSize = true,
                Margin = new Padding(4, 6, 10, 0)
            };

            _chkSingleRewriteInterop = new CheckBox
            {
                Text = "Rewrite c_ptr / c_f_pointer",
                Checked = true,
                AutoSize = true,
                Margin = new Padding(4, 6, 4, 0)
            };

            topBar.Controls.AddRange(new Control[]
            {
                btnOpen, btnConvert, btnSave, btnCopy,
                lblClass, _txtClassName, _chkFixedForm, _chkSingleEmitHelpers,
                _chkSingleRealAsFloat, _chkSingleRewriteInterop
            });

            _splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical
            };

            var codeFont = new Font("Consolas", 10f);

            var lblLeft = new Label
            {
                Text = "Fortran Source (drag & drop file here or paste code):",
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(6, 4, 0, 0),
                BackColor = SystemColors.ControlLight
            };

            _txtFortran = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                AcceptsTab = true,
                MaxLength = 0,
                Font = codeFont,
                AllowDrop = true
            };
            _txtFortran.KeyDown += EnableCtrlASelectAll;
            _txtFortran.DragEnter += OnFortranDragEnter;
            _txtFortran.DragDrop += OnFortranDragDrop;

            var lblRight = new Label
            {
                Text = "Converted C# (.NET Framework 4.8):",
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(6, 4, 0, 0),
                BackColor = SystemColors.ControlLight
            };

            _txtCSharp = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BackColor = Color.White,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                MaxLength = 0,
                Font = codeFont
            };
            _txtCSharp.KeyDown += EnableCtrlASelectAll;

            _splitContainer.Panel1.Controls.Add(_txtFortran);
            _splitContainer.Panel1.Controls.Add(lblLeft);
            _splitContainer.Panel2.Controls.Add(_txtCSharp);
            _splitContainer.Panel2.Controls.Add(lblRight);

            page.Controls.Add(_splitContainer);
            page.Controls.Add(topBar);
        }

        private void BuildBatchTab(TabPage page)
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14),
                ColumnCount = 3,
                RowCount = 6
            };

            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));

            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Row 0: Input folder
            layout.Controls.Add(new Label { Text = "Input Folder:", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 0);
            _txtInputFolder = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(4, 6, 4, 4) };
            layout.Controls.Add(_txtInputFolder, 1, 0);
            var btnBrowseIn = new Button { Text = "Browse...", Dock = DockStyle.Fill, Margin = new Padding(4) };
            btnBrowseIn.Click += OnBrowseInputFolder;
            layout.Controls.Add(btnBrowseIn, 2, 0);

            // Row 1: Output folder
            layout.Controls.Add(new Label { Text = "Output Folder:", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 1);
            _txtOutputFolder = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(4, 6, 4, 4) };
            layout.Controls.Add(_txtOutputFolder, 1, 1);
            var btnBrowseOut = new Button { Text = "Browse...", Dock = DockStyle.Fill, Margin = new Padding(4) };
            btnBrowseOut.Click += OnBrowseOutputFolder;
            layout.Controls.Add(btnBrowseOut, 2, 1);

            // Row 2: Options
            var optPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = true,
                Padding = new Padding(0, 4, 0, 4)
            };

            _chkRecursive = new CheckBox { Text = "Include subfolders", Checked = true, AutoSize = true, Margin = new Padding(0, 4, 16, 4) };
            _chkSkipOrphanedFiles = new CheckBox { Text = "Skip orphaned files not in .vfproj", Checked = true, AutoSize = true, Margin = new Padding(0, 4, 16, 4) };
            var lblHelpers = new Label { Text = "Helpers:", AutoSize = true, Margin = new Padding(0, 8, 4, 4) };
            _cmbBatchHelperMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 250,
                Margin = new Padding(0, 4, 16, 4)
            };
            _cmbBatchHelperMode.Items.AddRange(new object[]
            {
                "Shared files once (recommended)",
                "Embed in each .cs file",
                "None (already in project)"
            });
            _cmbBatchHelperMode.SelectedIndex = 0;
            var helperGroup = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            helperGroup.Controls.Add(lblHelpers);
            helperGroup.Controls.Add(_cmbBatchHelperMode);

            _chkBatchRealAsFloat = new CheckBox { Text = "Map REAL to float (32-bit)", Checked = false, AutoSize = true, Margin = new Padding(0, 4, 16, 4) };
            _chkBatchRewriteInterop = new CheckBox { Text = "Rewrite c_ptr / c_f_pointer to managed types", Checked = true, AutoSize = true, Margin = new Padding(0, 4, 0, 4) };
            _chkGenerateCsproj = new CheckBox
            {
                Text = "Generate .NET 4.8 .csproj",
                Checked = true,
                AutoSize = true,
                Margin = new Padding(0, 4, 16, 4)
            };

            _chkRunCompileCheck = new CheckBox
            {
                Text = "Run C# compile check after conversion",
                Checked = true,
                AutoSize = true,
                Margin = new Padding(0, 4, 16, 4)
            };

            _chkGenerateCsproj.CheckedChanged += (s, e) =>
            {
                _chkRunCompileCheck.Enabled = _chkGenerateCsproj.Checked;
                if (!_chkGenerateCsproj.Checked) _chkRunCompileCheck.Checked = false;
            };

            optPanel.Controls.Add(_chkGenerateCsproj);
            optPanel.Controls.Add(_chkRunCompileCheck);

            optPanel.Controls.Add(_chkRecursive);
            optPanel.Controls.Add(_chkSkipOrphanedFiles);
            optPanel.Controls.Add(helperGroup);
            optPanel.Controls.Add(_chkBatchRealAsFloat);
            optPanel.Controls.Add(_chkBatchRewriteInterop);
            layout.Controls.Add(optPanel, 1, 2);
            layout.SetColumnSpan(optPanel, 2);

            // Row 3: Action buttons
            var actionPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            _btnRunBatch = new Button
            {
                Text = "Convert Folder (2-Pass Cross-Module)",
                AutoSize = true,
                Height = 32,
                Font = new Font(Font, FontStyle.Bold)
            };
            _btnRunBatch.Click += OnRunBatchConvert;

            _btnOpenOutput = new Button
            {
                Text = "Open Output Folder",
                AutoSize = true,
                Height = 32,
                Enabled = false,
                Margin = new Padding(10, 3, 0, 0)
            };
            _btnOpenOutput.Click += OnOpenOutputFolder;

            _btnOpenReport = new Button
            {
                Text = "Open Compile Report",
                AutoSize = true,
                Height = 32,
                Enabled = false,
                Margin = new Padding(10, 3, 0, 0)
            };
            _btnOpenReport.Click += OnOpenCompileReport;

            actionPanel.Controls.Add(_btnOpenReport);

            actionPanel.Controls.Add(_btnRunBatch);
            actionPanel.Controls.Add(_btnOpenOutput);
            layout.Controls.Add(actionPanel, 1, 3);
            layout.SetColumnSpan(actionPanel, 2);

            // Row 4: Progress bar
            _progressBar = new ProgressBar { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
            layout.Controls.Add(_progressBar, 0, 4);
            layout.SetColumnSpan(_progressBar, 3);

            // Row 5: Conversion log
            _txtBatchLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BackColor = Color.White,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                MaxLength = 0,
                Font = new Font("Consolas", 9.5f)
            };
            _txtBatchLog.KeyDown += EnableCtrlASelectAll;
            layout.Controls.Add(_txtBatchLog, 0, 5);
            layout.SetColumnSpan(_txtBatchLog, 3);

            page.Controls.Add(layout);
        }

        private void OnOpenSingleFile(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Select Fortran Source File";
                dlg.Filter = "Fortran Files (*.f90;*.f95;*.f;*.for;*.f03;*.f08)|*.f90;*.f95;*.f;*.for;*.f03;*.f08|All Files (*.*)|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    LoadSingleFortranFile(dlg.FileName);
                }
            }
        }

        private void LoadSingleFortranFile(string filePath)
        {
            try
            {
                _currentSourcePath = filePath;
                _txtFortran.Text = File.ReadAllText(filePath).Replace("\r\n", "\n").Replace("\n", "\r\n");
                _txtClassName.Text = SanitizeIdentifier(Path.GetFileNameWithoutExtension(filePath));
                _chkFixedForm.Checked = IsFixedFormExtension(Path.GetExtension(filePath));
                _lblStatus.Text = "Loaded: " + filePath;
                ConvertCurrentText();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Failed to read file:\n" + ex.Message, "Read Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnConvertSingle(object sender, EventArgs e)
        {
            ConvertCurrentText();
        }

        private void ConvertCurrentText()
        {
            if (string.IsNullOrWhiteSpace(_txtFortran.Text))
            {
                MessageBox.Show(this, "Please open a Fortran file or paste Fortran code first.", "No Input", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                string className = SanitizeIdentifier(_txtClassName.Text);
                var converter = new FortranConverter
                {
                    MapRealToFloat = _chkSingleRealAsFloat.Checked,
                    RewriteInteropPointers = _chkSingleRewriteInterop.Checked
                };

                string csharp = converter.Convert(
                    _txtFortran.Text,
                    className,
                    _chkFixedForm.Checked,
                    _chkSingleEmitHelpers.Checked);

                _txtCSharp.Text = csharp;
                int lineCount = csharp.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).Length;
                _lblStatus.Text = "Converted successfully (" + lineCount + " lines of C#).";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Conversion error:\n" + ex.Message, "Conversion Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _lblStatus.Text = "Conversion failed.";
            }
        }

        private void OnSaveSingleCSharp(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtCSharp.Text))
            {
                MessageBox.Show(this, "Nothing to save. Convert a Fortran file first.", "No Output", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "Save Converted C# File";
                dlg.Filter = "C# Source File (*.cs)|*.cs|All Files (*.*)|*.*";
                dlg.FileName = !string.IsNullOrEmpty(_currentSourcePath)
                    ? Path.GetFileNameWithoutExtension(_currentSourcePath) + ".cs"
                    : SanitizeIdentifier(_txtClassName.Text) + ".cs";

                if (!string.IsNullOrEmpty(_currentSourcePath))
                {
                    dlg.InitialDirectory = Path.GetDirectoryName(_currentSourcePath);
                }

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(dlg.FileName, _txtCSharp.Text);
                    _lblStatus.Text = "Saved: " + dlg.FileName;
                }
            }
        }

        private void OnCopyCSharp(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_txtCSharp.Text))
            {
                Clipboard.SetText(_txtCSharp.Text);
                _lblStatus.Text = "C# code copied to clipboard.";
            }
        }

        private void OnFortranDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        private void OnFortranDragDrop(object sender, DragEventArgs e)
        {
            var dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (dropped != null && dropped.Length > 0 && File.Exists(dropped[0]))
            {
                LoadSingleFortranFile(dropped[0]);
            }
        }

        private void OnBrowseInputFolder(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Select folder containing Fortran source files";
                if (Directory.Exists(_txtInputFolder.Text))
                {
                    dlg.SelectedPath = _txtInputFolder.Text;
                }

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtInputFolder.Text = dlg.SelectedPath;
                    if (string.IsNullOrWhiteSpace(_txtOutputFolder.Text))
                    {
                        _txtOutputFolder.Text = Path.Combine(dlg.SelectedPath, "ConvertedCSharp");
                    }
                }
            }
        }

        private void OnBrowseOutputFolder(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Select output folder for converted C# files";
                if (Directory.Exists(_txtOutputFolder.Text))
                {
                    dlg.SelectedPath = _txtOutputFolder.Text;
                }

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtOutputFolder.Text = dlg.SelectedPath;
                }
            }
        }

        private async void OnRunBatchConvert(object sender, EventArgs e)
        {
            string inputDir = _txtInputFolder.Text.Trim();
            string outputDir = string.IsNullOrWhiteSpace(_txtOutputFolder.Text)
                ? Path.Combine(inputDir, "ConvertedCSharp")
                : _txtOutputFolder.Text.Trim();

            if (!Directory.Exists(inputDir))
            {
                MessageBox.Show(this, "Input folder does not exist.", "Invalid Folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _txtOutputFolder.Text = outputDir;
            _txtBatchLog.Clear();
            _btnRunBatch.Enabled = false;
            _btnOpenOutput.Enabled = false;
            _btnOpenReport.Enabled = false;
            _lastCompileReportPath = null;
            _progressBar.Value = 0;

            bool recursive = _chkRecursive.Checked;
            bool skipOrphaned = _chkSkipOrphanedFiles.Checked;
            BatchHelperMode helperMode = (BatchHelperMode)_cmbBatchHelperMode.SelectedIndex;
            bool mapRealToFloat = _chkBatchRealAsFloat.Checked;
            bool rewriteInterop = _chkBatchRewriteInterop.Checked;
            bool generateCsproj = _chkGenerateCsproj.Checked;
            bool runCompileCheck = generateCsproj && _chkRunCompileCheck.Checked;

            IProgress<BatchProgress> progress = new UiProgress<BatchProgress>(this, p =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                if (p.Total > 0)
                {
                    _progressBar.Maximum = p.Total;
                    _progressBar.Value = Math.Min(p.Current, p.Total);
                }
                if (!string.IsNullOrEmpty(p.Message))
                {
                    _txtBatchLog.AppendText(p.Message + Environment.NewLine);
                    _lblStatus.Text = p.Message;
                }
            });

            try
            {
                BatchRunResult result = await Task.Run(() =>
                    RunBatchWork(inputDir, outputDir, recursive, skipOrphaned, helperMode, mapRealToFloat, rewriteInterop, generateCsproj, runCompileCheck, progress));

                _btnOpenOutput.Enabled = Directory.Exists(outputDir);

                if (result.CompileResult != null && !string.IsNullOrEmpty(result.CompileResult.ReportPath) && File.Exists(result.CompileResult.ReportPath))
                {
                    _lastCompileReportPath = result.CompileResult.ReportPath;
                    _btnOpenReport.Enabled = true;
                }

                string statusText = "Batch conversion complete: " + result.ConvertedCount + " file(s) converted.";
                if (result.CompileResult != null)
                {
                    statusText += " " + result.CompileResult.SummaryMessage;
                }
                _lblStatus.Text = statusText;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Batch conversion failed:\n" + ex.Message, "Batch Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _lblStatus.Text = "Batch conversion failed.";
            }
            finally
            {
                _btnRunBatch.Enabled = true;
            }
        }

        private static BatchRunResult RunBatchWork(
            string inputDir,
            string outputDir,
            bool recursive,
            bool skipOrphaned,
            BatchHelperMode helperMode,
            bool mapRealToFloat,
            bool rewriteInterop,
            bool generateCsproj,
            bool runCompileCheck,
            IProgress<BatchProgress> progress)
        {
            SearchOption searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            string outPrefix = Path.GetFullPath(outputDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var files = Directory.GetFiles(inputDir, "*.*", searchOption)
                .Where(f => !Path.GetFullPath(f).StartsWith(outPrefix, StringComparison.OrdinalIgnoreCase) &&
                            FortranExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToList();

            if (files.Count == 0)
            {
                progress.Report(new BatchProgress { Current = 0, Total = 1, Message = "No Fortran files found in: " + inputDir });
                return new BatchRunResult { ConvertedCount = 0 };
            }

            if (skipOrphaned)
            {
                var projIndex = new ProjectMembershipIndex();
                projIndex.IndexDirectory(inputDir);
                if (projIndex.HasProjects)
                {
                    var kept = new List<string>(files.Count);
                    var skipped = new List<string>();
                    foreach (string f in files)
                    {
                        if (projIndex.ContainsFile(f)) kept.Add(f);
                        else skipped.Add(f);
                    }
                    if (kept.Count > 0 && skipped.Count > 0)
                    {
                        foreach (string sf in skipped)
                        {
                            string relSkip = sf.Substring(inputDir.Length).TrimStart(Path.DirectorySeparatorChar);
                            string staleCs = Path.ChangeExtension(Path.Combine(outputDir, relSkip), ".cs");
                            try { if (File.Exists(staleCs)) File.Delete(staleCs); } catch { }
                        }
                        progress.Report(new BatchProgress
                        {
                            Current = 0,
                            Total = 0,
                            Message = "[Filter] Using .vfproj project files: keeping " + kept.Count + " file(s), skipping " + skipped.Count + " orphaned file(s)."
                        });
                        files = kept;
                    }
                }
            }

            Directory.CreateDirectory(outputDir);
            var converter = new FortranConverter
            {
                MapRealToFloat = mapRealToFloat,
                RewriteInteropPointers = rewriteInterop
            };

            bool embedHelpersPerFile = helperMode == BatchHelperMode.EmbedInEachFile;
            bool anyUsedRuntime = false;
            bool anyUsedFileIo = false;

            int extraSteps = (generateCsproj ? 1 : 0) + (runCompileCheck ? 1 : 0);
            int totalSteps = (files.Count * 2) + extraSteps;
            int step = 0;

            if (generateCsproj && embedHelpersPerFile)
            {
                progress.Report(new BatchProgress
                {
                    Current = 0,
                    Total = totalSteps,
                    Message = "[WARN] 'Embed in each .cs file' with .csproj generation can cause duplicate FortranRuntime/FortranFileIO errors. Prefer 'Shared files once'."
                });
            }

            progress.Report(new BatchProgress { Current = 0, Total = totalSteps, Message = "Pass 1: Scanning " + files.Count + " file(s) for modules, derived types, and subroutine signatures..." });

            converter.BeginBatchRegistration(inputDir);
            foreach (string file in files)
            {
                step++;
                try
                {
                    string fallbackClass = SanitizeIdentifier(Path.GetFileNameWithoutExtension(file));
                    converter.RegisterFile(file, File.ReadAllText(file), fallbackClass, IsFixedFormExtension(Path.GetExtension(file)));
                    progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = "  [Scan] " + Path.GetFileName(file) });
                }
                catch (Exception ex)
                {
                    progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = "  [Scan Error] " + Path.GetFileName(file) + ": " + ex.Message });
                }
            }
            converter.FinalizeBatchRegistration();

            progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = "Pass 2: Converting files to C# (.NET Framework 4.8)..." });

            int successCount = 0;
            foreach (string file in files)
            {
                step++;
                try
                {
                    string relative = file.Substring(inputDir.Length).TrimStart(Path.DirectorySeparatorChar);
                    string dest = Path.ChangeExtension(Path.Combine(outputDir, relative), ".cs");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));

                    string fallbackClass = SanitizeIdentifier(Path.GetFileNameWithoutExtension(file));
                    string csharp = converter.ConvertFile(
                        file,
                        File.ReadAllText(file),
                        fallbackClass,
                        IsFixedFormExtension(Path.GetExtension(file)),
                        embedHelpersPerFile);

                    if (converter.UsedRuntimeHelpers) anyUsedRuntime = true;
                    if (converter.UsedFileIoHelpers) anyUsedFileIo = true;

                    File.WriteAllText(dest, csharp);
                    successCount++;
                    progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = "  [OK] " + relative + " -> " + Path.GetFileName(dest) });
                }
                catch (Exception ex)
                {
                    progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = "  [ERROR] " + Path.GetFileName(file) + ": " + ex.Message });
                }
            }

            // Emit shared helper files once at output root
            if (helperMode == BatchHelperMode.SharedFilesOnce)
            {
                if (converter.HasCommonBlocks)
                {
                    string commonsCode = converter.BuildSharedCommonBlocksFile();
                    if (converter.UsedRuntimeHelpers) anyUsedRuntime = true;

                    if (!string.IsNullOrEmpty(commonsCode))
                    {
                        File.WriteAllText(Path.Combine(outputDir, "FortranCommons.cs"), commonsCode);
                        progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = "  [Shared] Generated FortranCommons.cs" });
                    }
                }

                if (anyUsedRuntime || anyUsedFileIo || successCount > 0)
                {
                    File.WriteAllText(Path.Combine(outputDir, "FortranRuntime.cs"), FortranHelperTemplates.BuildStandaloneRuntimeFile());
                    progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = "  [Shared] Generated FortranRuntime.cs" });
                }

                if (anyUsedFileIo || anyUsedRuntime)
                {
                    File.WriteAllText(Path.Combine(outputDir, "FortranFileIO.cs"), FortranHelperTemplates.BuildStandaloneFileIoFile());
                    progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = "  [Shared] Generated FortranFileIO.cs" });
                }
            }

            string csprojPath = null;
            if (generateCsproj)
            {
                step++;
                string projName = new DirectoryInfo(inputDir).Name + "_Converted";
                csprojPath = ProjectBuildService.GenerateNet48Csproj(outputDir, projName);
                progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = "  [Project] Generated " + Path.GetFileName(csprojPath) });
            }

            CompileCheckResult compileResult = null;
            if (runCompileCheck && !string.IsNullOrEmpty(csprojPath))
            {
                step++;
                compileResult = ProjectBuildService.RunCompileCheck(
                    csprojPath,
                    msg => progress.Report(new BatchProgress { Current = step, Total = totalSteps, Message = msg }));
            }

            progress.Report(new BatchProgress
            {
                Current = totalSteps,
                Total = totalSteps,
                Message = "Done. Converted " + successCount + " of " + files.Count + " file(s) to: " + outputDir
            });

            return new BatchRunResult
            {
                ConvertedCount = successCount,
                CompileResult = compileResult
            };
        }

        private void OnOpenOutputFolder(object sender, EventArgs e)
        {
            if (Directory.Exists(_txtOutputFolder.Text))
            {
                Process.Start("explorer.exe", _txtOutputFolder.Text);
            }
        }

        private void OnOpenCompileReport(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_lastCompileReportPath) && File.Exists(_lastCompileReportPath))
            {
                Process.Start(new ProcessStartInfo(_lastCompileReportPath) { UseShellExecute = true });
            }
        }

        private static void EnableCtrlASelectAll(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.A)
            {
                var tb = sender as TextBox;
                if (tb != null)
                {
                    tb.SelectAll();
                    e.SuppressKeyPress = true;
                }
            }
        }

        private static bool IsFixedFormExtension(string ext)
        {
            string lower = (ext ?? string.Empty).ToLowerInvariant();
            return lower == ".f" || lower == ".for";
        }

        private static string SanitizeIdentifier(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "ConvertedProgram";
            var chars = name.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray();
            string cleaned = new string(chars);
            return char.IsDigit(cleaned[0]) ? "_" + cleaned : cleaned;
        }
    }
}