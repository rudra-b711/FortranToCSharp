namespace FortranToCSharp
{
    internal static class FortranHelperTemplates
    {
        public const string RuntimeClassCode = @"    public struct FortranComplex
    {
        public double Real;
        public double Imag;

        public FortranComplex(double real, double imag = 0.0)
        {
            Real = real;
            Imag = imag;
        }

        public FortranComplex Conjugate() { return new FortranComplex(Real, -Imag); }
        public static double Abs(FortranComplex z) { return Math.Sqrt(z.Real * z.Real + z.Imag * z.Imag); }

        public static FortranComplex Sqrt(FortranComplex z)
        {
            double r = Abs(z);
            if (r == 0.0) return new FortranComplex(0.0, 0.0);
            double re = Math.Sqrt(0.5 * (r + z.Real));
            double im = Math.Sqrt(0.5 * (r - z.Real));
            if (z.Imag < 0.0) im = -im;
            return new FortranComplex(re, im);
        }

        public static FortranComplex Pow(FortranComplex z, double p)
        {
            double r = Abs(z);
            if (r == 0.0) return new FortranComplex(0.0, 0.0);
            double theta = Math.Atan2(z.Imag, z.Real);
            double rp = Math.Pow(r, p);
            return new FortranComplex(rp * Math.Cos(p * theta), rp * Math.Sin(p * theta));
        }

        public static FortranComplex Pow(FortranComplex a, FortranComplex b)
        {
            double r = Abs(a);
            if (r == 0.0) return new FortranComplex(0.0, 0.0);
            double theta = Math.Atan2(a.Imag, a.Real);
            double logR = Math.Log(r);
            double realExp = b.Real * logR - b.Imag * theta;
            double imagExp = b.Real * theta + b.Imag * logR;
            double mag = Math.Exp(realExp);
            return new FortranComplex(mag * Math.Cos(imagExp), mag * Math.Sin(imagExp));
        }

        public static implicit operator FortranComplex(double d) { return new FortranComplex(d, 0.0); }
        public static implicit operator FortranComplex(int i) { return new FortranComplex(i, 0.0); }
        public static FortranComplex operator +(FortranComplex a, FortranComplex b) { return new FortranComplex(a.Real + b.Real, a.Imag + b.Imag); }
        public static FortranComplex operator -(FortranComplex a, FortranComplex b) { return new FortranComplex(a.Real - b.Real, a.Imag - b.Imag); }
        public static FortranComplex operator -(FortranComplex a) { return new FortranComplex(-a.Real, -a.Imag); }
        public static FortranComplex operator *(FortranComplex a, FortranComplex b) { return new FortranComplex(a.Real * b.Real - a.Imag * b.Imag, a.Real * b.Imag + a.Imag * b.Real); }
        public static FortranComplex operator /(FortranComplex a, FortranComplex b)
        {
            double den = b.Real * b.Real + b.Imag * b.Imag;
            return new FortranComplex((a.Real * b.Real + a.Imag * b.Imag) / den, (a.Imag * b.Real - a.Real * b.Imag) / den);
        }
        public static bool operator ==(FortranComplex a, FortranComplex b) { return a.Real == b.Real && a.Imag == b.Imag; }
        public static bool operator !=(FortranComplex a, FortranComplex b) { return !(a == b); }
        public override bool Equals(object obj) { return obj is FortranComplex && this == (FortranComplex)obj; }
        public override int GetHashCode() { return Real.GetHashCode() ^ Imag.GetHashCode(); }
        public override string ToString() { return ""("" + Real + "", "" + Imag + "")""; }
    }

    public static class FortranPortLib
    {
        public const int FPE_DLR_INVALID = 1;
        public const int FPE_DLR_DENORMAL = 2;
        public const int FPE_DLR_ZERODIVIDE = 4;
        public const int FPE_DLR_OVERFLOW = 8;
        public const int FPE_DLR_UNDERFLOW = 16;
        public const int FPE_DLR_INEXACT = 32;
        public const int SIG_DLR_BREAK = 21;
        public const int SIG_DLR_ABORT = 22;
        public const int SIG_DLR_FPE = 8;
        public const int SRT_DLR_INTEGER4 = 2;
        public const int _DLR_MAXPATH = 260;
        public const int _DLR_MAX_PATH = 260;
        public const int FILE_DLR_FIRST = 0;
        public const int FILE_DLR_LAST = -1;
        public const int FILE_DLR_ERROR = -2;
        public const int c_int = 4;
        public const int c_char = 1;
        public const int c_double = 8;
        public const int STARTF_USESHOWWINDOW = 1;
        public const int SW_HIDE = 0;
        public const int SW_SHOWNORMAL = 1;
        public const int SW_MINIMIZE = 6;
        public const int WAIT_OBJECT_0 = 0;
        public const int infinite = -1;
        public const int INFINITE = -1;
        public const int NULL = 0;
        public const string null_character = null;
        public const int NULL_security_attributes = 0;
        public const int SIG_DLR_TERM = 15;
        public const int SIG_DLR_INT = 2;

        public static int RAISEQQ(int sig) { return raiseQQ(sig); }
        public static void ABORT(string msg = """") { Abort(msg); }
        public static int CHDIR(string dir) { return chdir(dir); }
        public static void OMP_SET_NUM_THREADS(int n) { Omp_Set_Num_Threads(n); }
        public static int NLSFORMATCURRENCY(out string outStr, string inStr) { return NLSFormatCurrency(out outStr, inStr); }

        public struct T_STARTUPINFO
        {
            public int cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwflags;
            public int wshowwindow;
            public int cbReserved2;
            public int lpReserved2;
            public long hStdInput;
            public long hStdOutput;
            public long hStdError;
            public static T_STARTUPINFO CreateDefault() { return new T_STARTUPINFO(); }
        }

        public struct T_PROCESS_INFORMATION
        {
            public long hprocess;
            public long hthread;
            public int dwprocessid;
            public int dwthreadid;
            public static T_PROCESS_INFORMATION CreateDefault() { return new T_PROCESS_INFORMATION(); }
        }

        private static readonly System.Collections.Generic.Dictionary<long, System.Diagnostics.Process> _spawnedProcs =
            new System.Collections.Generic.Dictionary<long, System.Diagnostics.Process>();
        private static long _nextProcHandle = 100;

        public struct FILE_DLR_INFO
        {
            public string name;
            public int length;
            public int creation;
            public int lastwrite;
            public int permit;
            public static FILE_DLR_INFO CreateDefault() { return new FILE_DLR_INFO { name = new string(' ', 256) }; }
        }

        public struct FILE_DLR_INFOI8
        {
            public string name;
            public long length;
            public long creation;
            public long lastwrite;
            public int permit;
            public static FILE_DLR_INFOI8 CreateDefault() { return new FILE_DLR_INFOI8 { name = new string(' ', 256) }; }
        }

        private static readonly System.Collections.Generic.Dictionary<int, System.Tuple<string[], int>> _fileFindHandles =
            new System.Collections.Generic.Dictionary<int, System.Tuple<string[], int>>();
        private static int _nextFileFindHandle = 1;

        public static int GETFILEINFOQQ(string files, ref FILE_DLR_INFO info, ref int handle)
        {
            var i8 = FILE_DLR_INFOI8.CreateDefault();
            int len = GETFILEINFOQQI8(files, ref i8, ref handle);
            info.name = i8.name;
            info.length = (int)Math.Min(int.MaxValue, i8.length);
            info.creation = (int)i8.creation;
            info.lastwrite = (int)i8.lastwrite;
            info.permit = i8.permit;
            return len;
        }

        public static int GETFILEINFOQQI8(string files, ref FILE_DLR_INFOI8 info, ref int handle)
        {
            try
            {
                if (handle == FILE_DLR_FIRST)
                {
                    string p = (files ?? string.Empty).Trim();
                    string dir = System.IO.Path.GetDirectoryName(p);
                    if (string.IsNullOrEmpty(dir)) dir = System.IO.Directory.GetCurrentDirectory();
                    string pat = System.IO.Path.GetFileName(p);
                    if (string.IsNullOrEmpty(pat)) pat = ""*"";
                    string[] matches = System.IO.Directory.Exists(dir) ? System.IO.Directory.GetFiles(dir, pat) : new string[0];
                    if (matches.Length == 0) { handle = FILE_DLR_LAST; return 0; }
                    int h = _nextFileFindHandle++;
                    _fileFindHandles[h] = System.Tuple.Create(matches, 0);
                    handle = h;
                }
                System.Tuple<string[], int> state;
                if (!_fileFindHandles.TryGetValue(handle, out state) || state.Item2 >= state.Item1.Length)
                {
                    _fileFindHandles.Remove(handle);
                    handle = FILE_DLR_LAST;
                    return 0;
                }
                string full = state.Item1[state.Item2];
                int nextIdx = state.Item2 + 1;
                _fileFindHandles[handle] = System.Tuple.Create(state.Item1, nextIdx);
                string fn = System.IO.Path.GetFileName(full) ?? string.Empty;
                info.name = fn.PadRight(256);
                try { info.length = new System.IO.FileInfo(full).Length; } catch { info.length = 0; }
                return fn.Length;
            }
            catch { handle = FILE_DLR_ERROR; return 0; }
        }

        public static int GETENVQQ(string name, out string val) { val = Environment.GetEnvironmentVariable(name) ?? string.Empty; return val.Length; }
        public static bool SETENVQQ(string env)
        {
            if (string.IsNullOrEmpty(env)) return false;
            int eq = env.IndexOf('=');
            if (eq <= 0) return false;
            Environment.SetEnvironmentVariable(env.Substring(0, eq).Trim(), env.Substring(eq + 1));
            return true;
        }
        public static int RENAMEFILEQQ(string oldName, string newName)
        {
            try
            {
                string o = (oldName ?? string.Empty).Trim();
                string n = (newName ?? string.Empty).Trim();
                if (System.IO.File.Exists(n)) System.IO.File.Delete(n);
                if (System.IO.File.Exists(o)) { System.IO.File.Move(o, n); return 1; }
                return 0;
            }
            catch { return 0; }
        }
        public static int DELFILESQQ(string pattern)
        {
            int count = 0;
            try
            {
                string p = (pattern ?? string.Empty).Trim();
                string dir = System.IO.Path.GetDirectoryName(p);
                if (string.IsNullOrEmpty(dir)) dir = System.IO.Directory.GetCurrentDirectory();
                string pat = System.IO.Path.GetFileName(p);
                foreach (string f in System.IO.Directory.GetFiles(dir, pat))
                {
                    System.IO.File.Delete(f);
                    count++;
                }
            }
            catch { }
            return count;
        }
        public static int FULLPATHQQ(string rel, out string full)
        {
            try { full = System.IO.Path.GetFullPath((rel ?? string.Empty).Trim()); return full.Length; }
            catch { full = rel ?? string.Empty; return 0; }
        }
        public static int GETCWD(out string dir) { dir = System.IO.Directory.GetCurrentDirectory(); return 0; }
        public static bool CHANGEDIRQQ(string dir) { try { System.IO.Directory.SetCurrentDirectory((dir ?? string.Empty).Trim()); return true; } catch { return false; } }
        public static bool MAKEDIRQQ(string dir) { try { System.IO.Directory.CreateDirectory((dir ?? string.Empty).Trim()); return true; } catch { return false; } }
        public static int SYSTEM(string cmd) { return SYSTEMQQ(cmd) ? 0 : -1; }
        public static string GETDRIVESQQ()
        {
            var sb = new System.Text.StringBuilder();
            foreach (string d in System.IO.Directory.GetLogicalDrives()) if (!string.IsNullOrEmpty(d)) sb.Append(d[0]);
            return sb.ToString();
        }
        public static bool SYSTEMQQ(string cmd)
        {
            try
            {
                var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(""cmd.exe"", ""/c "" + cmd) { UseShellExecute = false, CreateNoWindow = true });
                if (p != null) { p.WaitForExit(); return p.ExitCode == 0; }
                return false;
            }
            catch { return false; }
        }
        public static string FDATE() { return DateTime.Now.ToString(""ddd MMM dd HH:mm:ss yyyy"", System.Globalization.CultureInfo.InvariantCulture); }
        public static void GETLOG(out string user) { user = Environment.UserName ?? string.Empty; }
        public static int IERRNO() { return 0; }
        public static int STAT(string path, int[] statb)
        {
            try
            {
                var fi = new System.IO.FileInfo((path ?? string.Empty).Trim());
                if (!fi.Exists) return -1;
                if (statb != null && statb.Length > 7) statb[7] = (int)fi.Length;
                return 0;
            }
            catch { return -1; }
        }
        public static int SIGNALQQ(int sig, object handler) { return 0; }
        public static int SIGNALQQ(int sig, Action handler) { return 0; }
        public static void SORTQQ(int[] arr, int count, int size) { if (arr != null && count > 0) Array.Sort(arr, 0, Math.Min(count, arr.Length)); }
        public static void TRACEBACKQQ(string msg = null, int userExitCode = 0) { }
        public static void SLEEPQQ(int ms) { System.Threading.Thread.Sleep(Math.Max(0, ms)); }
        public static long LOADLIBRARY(string name) { return 0; }
        public static long GETPROCADDRESS(long hMod, string proc) { return 0; }
        public static bool FREELIBRARY(long hMod) { return true; }
        public static int OMP_GET_THREAD_NUM() { return 0; }
        public static int OMP_GET_NUM_THREADS() { return 1; }
        public static int CreateProcess(string appName, string cmdLine, object procAttr, object threadAttr, bool inheritHandles, int creationFlags, object env, string curDir, ref T_STARTUPINFO si, out T_PROCESS_INFORMATION pi)
        {
            pi = T_PROCESS_INFORMATION.CreateDefault();
            try
            {
                string raw = (cmdLine ?? appName ?? string.Empty).Replace(""\0"", string.Empty).Trim();
                if (string.IsNullOrEmpty(raw)) return 0;
                var psi = new System.Diagnostics.ProcessStartInfo(""cmd.exe"", ""/c "" + raw) { UseShellExecute = false, CreateNoWindow = true };
                if (!string.IsNullOrWhiteSpace(curDir)) psi.WorkingDirectory = curDir.Trim();
                var p = System.Diagnostics.Process.Start(psi);
                if (p == null) return 0;
                long h = _nextProcHandle++;
                lock (_spawnedProcs) { _spawnedProcs[h] = p; }
                pi.hprocess = h;
                pi.dwprocessid = p.Id;
                return 1;
            }
            catch { return 0; }
        }
        public static int WaitForSingleObject(long handle, int ms)
        {
            System.Diagnostics.Process p = null;
            lock (_spawnedProcs) { _spawnedProcs.TryGetValue(handle, out p); }
            if (p == null) return WAIT_OBJECT_0;
            if (ms < 0) p.WaitForExit();
            else p.WaitForExit(ms);
            return WAIT_OBJECT_0;
        }
        public static int getexitcodeprocess(long handle, ref int exitCode)
        {
            System.Diagnostics.Process p = null;
            lock (_spawnedProcs) { _spawnedProcs.TryGetValue(handle, out p); }
            exitCode = (p != null && p.HasExited) ? p.ExitCode : 0;
            return 1;
        }
        public static int getexitcodeprocess(long handle, int lpExitCodePtr) { return 1; }
        public static int CloseHandle(long handle) { lock (_spawnedProcs) { _spawnedProcs.Remove(handle); } return 1; }
        public static int OMP_GET_MAX_THREADS() { return Environment.ProcessorCount; }
        public static void GETARG(int idx, out string arg)
        {
            string[] args = Environment.GetCommandLineArgs();
            arg = (idx >= 0 && idx < args.Length) ? args[idx] : string.Empty;
        }

        private static readonly System.Collections.Generic.Dictionary<object, int> _locIds = new System.Collections.Generic.Dictionary<object, int>();
        private static int _nextLocId = 1000;
        public static int LOC(object obj)
        {
            if (obj == null) return 0;
            if (obj.GetType().IsValueType) return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            lock (_locIds)
            {
                int id;
                if (!_locIds.TryGetValue(obj, out id)) { id = _nextLocId++; _locIds[obj] = id; }
                return id;
            }
        }
        public static int SIZEOF(object obj)
        {
            if (obj == null) return 0;
            if (obj is int || obj is float || obj is bool) return 4;
            if (obj is double || obj is long) return 8;
            if (obj is string) return ((string)obj).Length;
            Array arr = obj as Array;
            if (arr != null)
            {
                Type et = arr.GetType().GetElementType();
                int elemSz = (et == typeof(double) || et == typeof(long)) ? 8 : 4;
                return arr.Length * elemSz;
            }
            return 4;
        }
        public const int error_unit = 0;
        public const int output_unit = 6;
        public const int input_unit = 5;
        public const int int8 = 1;
        public const int int16 = 2;
        public const int int32 = 4;
        public const int int64 = 8;
        public const int real32 = 4;
        public const int real64 = 8;
        public const int real128 = 16;
        public const int _DLR_maxpath = 260;
        public static string FILE_DLR_CURDRIVE { get { return """"; } }
        public static int SIGNALQQ(int sig, Func<int, int> handler) { return 0; }
        public static int SIGNALQQ(int sig, Action<int> handler) { return 0; }
        public static int SIGNALQQ(int sig, Func<short, short> handler) { return 0; }
        public static int SIGNALQQ(int sig, Action<short> handler) { return 0; }
        public static int LNBLNK(string s) { return (s ?? string.Empty).TrimEnd().Length; }
        public static int RINDEX(string s, string sub)
        {
            string str = s ?? string.Empty;
            string pat = sub ?? string.Empty;
            if (pat.Length == 0) return str.Length + 1;
            int idx = str.LastIndexOf(pat, StringComparison.Ordinal);
            return idx >= 0 ? idx + 1 : 0;
        }
        public static double RTC() { return System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency; }
        public static int GETDRIVEDIRQQ(ref string dir) { dir = System.IO.Directory.GetCurrentDirectory(); return dir.Length; }
        public static int GETDRIVEDIRQQ(string dir) { return System.IO.Directory.GetCurrentDirectory().Length; }
        public static int raiseQQ(int sig) { return 0; }
        public static void Abort(string msg = """") { throw new OperationCanceledException(string.IsNullOrEmpty(msg) ? ""Aborted"" : msg); }
        public static int chdir(string dir) { try { System.IO.Directory.SetCurrentDirectory((dir ?? string.Empty).Trim()); return 0; } catch { return -1; } }
        public static void SLEEP(int seconds) { System.Threading.Thread.Sleep(Math.Max(0, seconds) * 1000); }
        public static void SLEEP(double seconds) { System.Threading.Thread.Sleep(Math.Max(0, (int)(seconds * 1000.0))); }
        public static void Omp_Set_Num_Threads(int n) { }
        public static int NLSFormatCurrency(out string outStr, string inStr)
        {
            double v;
            outStr = double.TryParse((inStr ?? string.Empty).Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v)
                ? v.ToString(""C"", System.Globalization.CultureInfo.CurrentCulture)
                : (inStr ?? string.Empty).Trim();
            return outStr.Length;
        }
        public static int NLSFormatCurrency(ref string outStr, string inStr, int dummy = 0)
        {
            string res;
            int len = NLSFormatCurrency(out res, inStr);
            outStr = res;
            return len;
        }
        public static bool is_iostat_end(int ios) { return ios < 0; }
        public static bool eof(int unit) { return FortranFileIO.IsEof(unit); }
        public static double DFLOAT(int x) { return (double)x; }
        public static double DFLOAT(long x) { return (double)x; }
        public static double DFLOAT(double x) { return x; }
        public static double DCOSD(double deg) { return Math.Cos(deg * Math.PI / 180.0); }
        public static double DSIND(double deg) { return Math.Sin(deg * Math.PI / 180.0); }
        public static double DATAND(double x) { return Math.Atan(x) * 180.0 / Math.PI; }
        public static void DATE_TIME(out string sdate, out string stime)
        {
            DateTime now = DateTime.Now;
            sdate = now.ToString(""MM/dd/yy"", System.Globalization.CultureInfo.InvariantCulture);
            stime = now.ToString(""HH:mm:ss"", System.Globalization.CultureInfo.InvariantCulture);
        }
        public static void REMOVE_NULL(ref string s) { s = (s ?? string.Empty).Replace(""\0"", "" ""); }

        private static double GetColMajor(Array arr, int r, int c, int ld)
        {
            double[,] d2 = arr as double[,];
            if (d2 != null) return d2[r, c];
            double[] d1 = arr as double[];
            if (d1 != null) return d1[r + c * ld];
            return 0.0;
        }
        private static void SetColMajor(Array arr, int r, int c, int ld, double val)
        {
            double[,] d2 = arr as double[,];
            if (d2 != null) { d2[r, c] = val; return; }
            double[] d1 = arr as double[];
            if (d1 != null) { d1[r + c * ld] = val; }
        }
        public static double DLANGE(string norm, int m, int n, Array a, int lda, double work = 0.0)
        {
            char nc = string.IsNullOrEmpty(norm) ? 'F' : char.ToUpperInvariant(norm[0]);
            if (nc == 'F' || nc == 'E')
            {
                double sum = 0.0;
                for (int c = 0; c < n; c++) for (int r = 0; r < m; r++) { double v = GetColMajor(a, r, c, lda); sum += v * v; }
                return Math.Sqrt(sum);
            }
            if (nc == 'M')
            {
                double mx = 0.0;
                for (int c = 0; c < n; c++) for (int r = 0; r < m; r++) mx = Math.Max(mx, Math.Abs(GetColMajor(a, r, c, lda)));
                return mx;
            }
            if (nc == '1' || nc == 'O')
            {
                double mx = 0.0;
                for (int c = 0; c < n; c++) { double s = 0.0; for (int r = 0; r < m; r++) s += Math.Abs(GetColMajor(a, r, c, lda)); if (s > mx) mx = s; }
                return mx;
            }
            double maxRow = 0.0;
            for (int r = 0; r < m; r++) { double s = 0.0; for (int c = 0; c < n; c++) s += Math.Abs(GetColMajor(a, r, c, lda)); if (s > maxRow) maxRow = s; }
            return maxRow;
        }
        public static void DNR2RR(int nrow, int ncol, Array a, int lda, out double nrm2) { nrm2 = DLANGE(""F"", nrow, ncol, a, lda); }
        public static void DGEMM(string transa, string transb, int m, int n, int k, double alpha, Array a, int lda, Array b, int ldb, double beta, Array c, int ldc)
        {
            bool ta = !string.IsNullOrEmpty(transa) && char.ToUpperInvariant(transa[0]) != 'N';
            bool tb = !string.IsNullOrEmpty(transb) && char.ToUpperInvariant(transb[0]) != 'N';
            double[,] res = new double[m, n];
            for (int i = 0; i < m; i++)
                for (int j = 0; j < n; j++)
                {
                    double sum = 0.0;
                    for (int l = 0; l < k; l++)
                    {
                        double av = ta ? GetColMajor(a, l, i, lda) : GetColMajor(a, i, l, lda);
                        double bv = tb ? GetColMajor(b, j, l, ldb) : GetColMajor(b, l, j, ldb);
                        sum += av * bv;
                    }
                    double prev = beta == 0.0 ? 0.0 : beta * GetColMajor(c, i, j, ldc);
                    res[i, j] = alpha * sum + prev;
                }
            for (int i = 0; i < m; i++) for (int j = 0; j < n; j++) SetColMajor(c, i, j, ldc, res[i, j]);
        }
        public static void DMRRRR(int ra, int ca, Array a, int lda, int rb, int cb, Array b, int ldb, int rc, int cc, Array c, int ldc)
        {
            DGEMM(""N"", ""N"", ra, cb, ca, 1.0, a, lda, b, ldb, 0.0, c, ldc);
        }
        public static void DMXTYF(int ra, int ca, Array a, int lda, int rb, int cb, Array b, int ldb, int rc, int cc, Array c, int ldc)
        {
            DGEMM(""T"", ""N"", ca, cb, ra, 1.0, a, lda, b, ldb, 0.0, c, ldc);
        }
        public static void DMXYTF(int ra, int ca, Array a, int lda, int rb, int cb, Array b, int ldb, int rc, int cc, Array c, int ldc)
        {
            DGEMM(""N"", ""T"", ra, rb, ca, 1.0, a, lda, b, ldb, 0.0, c, ldc);
        }
        private static int SolveLinearDense(int n, int nrhs, double[,] mat, double[,] rhs, int[] ipiv)
        {
            for (int k = 0; k < n; k++)
            {
                int piv = k;
                double maxA = Math.Abs(mat[k, k]);
                for (int i = k + 1; i < n; i++)
                {
                    double v = Math.Abs(mat[i, k]);
                    if (v > maxA) { maxA = v; piv = i; }
                }
                if (ipiv != null && k < ipiv.Length) ipiv[k] = piv + 1;
                if (maxA == 0.0) return k + 1;
                if (piv != k)
                {
                    for (int j = 0; j < n; j++) { double tmp = mat[k, j]; mat[k, j] = mat[piv, j]; mat[piv, j] = tmp; }
                    for (int j = 0; j < nrhs; j++) { double tmp = rhs[k, j]; rhs[k, j] = rhs[piv, j]; rhs[piv, j] = tmp; }
                }
                double diag = mat[k, k];
                for (int i = k + 1; i < n; i++)
                {
                    double f = mat[i, k] / diag;
                    mat[i, k] = f;
                    for (int j = k + 1; j < n; j++) mat[i, j] -= f * mat[k, j];
                    for (int j = 0; j < nrhs; j++) rhs[i, j] -= f * rhs[k, j];
                }
            }
            for (int j = 0; j < nrhs; j++)
            {
                for (int i = n - 1; i >= 0; i--)
                {
                    double s = rhs[i, j];
                    for (int k = i + 1; k < n; k++) s -= mat[i, k] * rhs[k, j];
                    rhs[i, j] = s / mat[i, i];
                }
            }
            return 0;
        }
        public static void DGESV(int n, int nrhs, Array a, int lda, int[] ipiv, Array b, int ldb, out int info)
        {
            double[,] mat = new double[n, n];
            double[,] rhs = new double[n, nrhs];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) mat[i, j] = GetColMajor(a, i, j, lda);
                for (int j = 0; j < nrhs; j++) rhs[i, j] = GetColMajor(b, i, j, ldb);
            }
            info = SolveLinearDense(n, nrhs, mat, rhs, ipiv);
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) SetColMajor(a, i, j, lda, mat[i, j]);
                for (int j = 0; j < nrhs; j++) SetColMajor(b, i, j, ldb, rhs[i, j]);
            }
        }
        public static void DLSLRG(int n, Array a, int lda, double[] b, int ipath, double[] x)
        {
            double[,] mat = new double[n, n];
            double[,] rhs = new double[n, 1];
            bool tr = ipath == 2;
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) mat[i, j] = tr ? GetColMajor(a, j, i, lda) : GetColMajor(a, i, j, lda);
                rhs[i, 0] = i < b.Length ? b[i] : 0.0;
            }
            SolveLinearDense(n, 1, mat, rhs, null);
            for (int i = 0; i < n && i < x.Length; i++) x[i] = rhs[i, 0];
        }
        public static void DPOTRF(string uplo, int n, Array a, int lda, out int info)
        {
            bool upper = string.IsNullOrEmpty(uplo) || char.ToUpperInvariant(uplo.Trim()[0]) == 'U';
            double[,] mat = new double[n, n];
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) mat[i, j] = GetColMajor(a, i, j, lda);
            info = 0;
            if (upper)
            {
                for (int j = 0; j < n; j++)
                {
                    double s = mat[j, j];
                    for (int k = 0; k < j; k++) s -= mat[k, j] * mat[k, j];
                    if (s <= 0.0) { info = j + 1; return; }
                    mat[j, j] = Math.Sqrt(s);
                    for (int k = j + 1; k < n; k++)
                    {
                        double t = mat[j, k];
                        for (int i = 0; i < j; i++) t -= mat[i, j] * mat[i, k];
                        mat[j, k] = t / mat[j, j];
                    }
                }
            }
            else
            {
                for (int j = 0; j < n; j++)
                {
                    double s = mat[j, j];
                    for (int k = 0; k < j; k++) s -= mat[j, k] * mat[j, k];
                    if (s <= 0.0) { info = j + 1; return; }
                    mat[j, j] = Math.Sqrt(s);
                    for (int i = j + 1; i < n; i++)
                    {
                        double t = mat[i, j];
                        for (int k = 0; k < j; k++) t -= mat[i, k] * mat[j, k];
                        mat[i, j] = t / mat[j, j];
                    }
                }
            }
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) SetColMajor(a, i, j, lda, mat[i, j]);
        }
        public static void DPOTRI(string uplo, int n, Array a, int lda, out int info)
        {
            bool upper = string.IsNullOrEmpty(uplo) || char.ToUpperInvariant(uplo.Trim()[0]) == 'U';
            double[,] tri = new double[n, n];
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) tri[i, j] = GetColMajor(a, i, j, lda);
            info = 0;
            for (int i = 0; i < n; i++) if (tri[i, i] == 0.0) { info = i + 1; return; }
            double[,] inv = new double[n, n];
            for (int col = 0; col < n; col++)
            {
                double[,] eye = new double[n, 1];
                eye[col, 0] = 1.0;
                double[,] full = new double[n, n];
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                        full[i, j] = upper ? (i <= j ? tri[i, j] : tri[j, i]) : (i >= j ? tri[i, j] : tri[j, i]);
                // Solve using full symmetric matrix reconstructed from Cholesky factor
                double[] y = new double[n];
                if (upper)
                {
                    for (int i = 0; i < n; i++) { double s = eye[i, 0]; for (int k = 0; k < i; k++) s -= tri[k, i] * y[k]; y[i] = s / tri[i, i]; }
                    for (int i = n - 1; i >= 0; i--) { double s = y[i]; for (int k = i + 1; k < n; k++) s -= tri[i, k] * inv[k, col]; inv[i, col] = s / tri[i, i]; }
                }
                else
                {
                    for (int i = 0; i < n; i++) { double s = eye[i, 0]; for (int k = 0; k < i; k++) s -= tri[i, k] * y[k]; y[i] = s / tri[i, i]; }
                    for (int i = n - 1; i >= 0; i--) { double s = y[i]; for (int k = i + 1; k < n; k++) s -= tri[k, i] * inv[k, col]; inv[i, col] = s / tri[i, i]; }
                }
            }
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) SetColMajor(a, i, j, lda, inv[i, j]);
        }
    }

    public sealed class DualRankArray<T>
    {
        private readonly T[] _arr1D;
        private readonly T[,] _arr2D;

        public DualRankArray(int d0_1d, int d0_2d, int d1_2d)
        {
            _arr1D = new T[Math.Max(0, d0_1d)];
            _arr2D = new T[Math.Max(0, d0_2d), Math.Max(0, d1_2d)];
        }

        public T this[int i]
        {
            get { return _arr1D[i]; }
            set { _arr1D[i] = value; }
        }

        public T this[int i, int j]
        {
            get { return _arr2D[i, j]; }
            set { _arr2D[i, j] = value; }
        }

        public void Clear()
        {
            Array.Clear(_arr1D, 0, _arr1D.Length);
            Array.Clear(_arr2D, 0, _arr2D.Length);
        }

        public void Fill(T val)
        {
            for (int i = 0; i < _arr1D.Length; i++) _arr1D[i] = val;
            int r0 = _arr2D.GetLength(0), r1 = _arr2D.GetLength(1);
            for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) _arr2D[i, j] = val;
        }

        public int Length { get { return _arr1D.Length; } }
        public static implicit operator T[](DualRankArray<T> a) { return a == null ? null : a._arr1D; }
        public static implicit operator T[,](DualRankArray<T> a) { return a == null ? null : a._arr2D; }
    }

    public static class FortranRuntime
    {
        [ThreadStatic]
        public static int LastAltReturn;

        private static int GetSliceCount(int start, int end, int step)
        {
            if (step == 0) throw new ArgumentException(""Slice step cannot be zero."");
            if ((step > 0 && end < start) || (step < 0 && end > start)) return 0;
            return ((end - start) / step) + 1;
        }

        public static int IntPow(int baseVal, int exp)
        {
            if (exp < 0) return baseVal == 1 ? 1 : (baseVal == -1 ? ((exp & 1) == 0 ? 1 : -1) : 0);
            if (exp == 0) return 1;
            int result = 1, b = baseVal, e = exp;
            while (e > 0)
            {
                if ((e & 1) != 0) result *= b;
                b *= b;
                e >>= 1;
            }
            return result;
        }

        public static int FortranModulo(int a, int p)
        {
            if (p == 0) return 0;
            int r = a % p;
            if (r != 0 && ((r < 0) != (p < 0))) r += p;
            return r;
        }

        public static double FortranModulo(double a, double p)
        {
            if (p == 0.0) return 0.0;
            double r = a % p;
            if (r != 0.0 && ((r < 0.0) != (p < 0.0))) r += p;
            return r;
        }

        public static int FortranIshft(int i, int shift)
        {
            if (shift == 0) return i;
            if (shift > 0) return shift >= 32 ? 0 : (i << shift);
            int r = -shift;
            return r >= 32 ? 0 : (int)((uint)i >> r);
        }

        public static int FortranCharToInt(string s)
        {
            string padded = (s ?? string.Empty).PadRight(4, ' ');
            int b0 = (byte)padded[0];
            int b1 = (byte)padded[1];
            int b2 = (byte)padded[2];
            int b3 = (byte)padded[3];
            return b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
        }

        public static double FortranCharToDouble(string s)
        {
            return (double)FortranCharToInt(s);
        }

        public static float FortranCharToFloat(string s)
        {
            return (float)FortranCharToInt(s);
        }

        private static T SeqCast<T>(object v)
        {
            if (v is T) return (T)v;
            if (typeof(T) == typeof(double)) return (T)(object)Convert.ToDouble(v);
            if (typeof(T) == typeof(float)) return (T)(object)Convert.ToSingle(v);
            if (typeof(T) == typeof(int)) return (T)(object)Convert.ToInt32(v);
            if (typeof(T) == typeof(bool)) return (T)(object)(Convert.ToDouble(v) != 0.0);
            if (typeof(T) == typeof(string)) return (T)(object)(v != null ? v.ToString() : string.Empty);
            return (T)Convert.ChangeType(v, typeof(T));
        }

        public static T[] SeqTo1D<T>(Array src)
        {
            if (src == null) return null;
            if (src.Rank == 1 && src is T[]) return (T[])((T[])src).Clone();
            T[] res = new T[src.Length];
            if (src.Rank == 1)
            {
                for (int i = 0; i < src.Length; i++) res[i] = SeqCast<T>(src.GetValue(i));
            }
            else if (src.Rank == 2)
            {
                int r0 = src.GetLength(0), r1 = src.GetLength(1), idx = 0;
                for (int c = 0; c < r1; c++)
                    for (int r = 0; r < r0; r++)
                        res[idx++] = SeqCast<T>(src.GetValue(r, c));
            }
            else if (src.Rank == 3)
            {
                int r0 = src.GetLength(0), r1 = src.GetLength(1), r2 = src.GetLength(2), idx = 0;
                for (int k = 0; k < r2; k++)
                    for (int c = 0; c < r1; c++)
                        for (int r = 0; r < r0; r++)
                            res[idx++] = SeqCast<T>(src.GetValue(r, c, k));
            }
            else
            {
                int idx = 0;
                foreach (object item in src) res[idx++] = SeqCast<T>(item);
            }
            return res;
        }

        public static void SeqFrom1D<T>(Array dst, T[] buf)
        {
            if (dst == null || buf == null) return;
            Type et = dst.GetType().GetElementType();
            Func<T, object> conv = val => et == typeof(int) ? (object)Convert.ToInt32(val)
                : (et == typeof(float) ? (object)Convert.ToSingle(val)
                : (et == typeof(double) ? (object)Convert.ToDouble(val)
                : (object)Convert.ChangeType(val, et)));
            if (dst.Rank == 1)
            {
                int n = Math.Min(dst.Length, buf.Length);
                if (dst is T[]) { Array.Copy(buf, dst, n); return; }
                for (int i = 0; i < n; i++) dst.SetValue(conv(buf[i]), i);
            }
            else if (dst.Rank == 2)
            {
                int r0 = dst.GetLength(0), r1 = dst.GetLength(1), idx = 0;
                for (int c = 0; c < r1 && idx < buf.Length; c++)
                    for (int r = 0; r < r0 && idx < buf.Length; r++)
                        dst.SetValue(conv(buf[idx++]), r, c);
            }
            else if (dst.Rank == 3)
            {
                int r0 = dst.GetLength(0), r1 = dst.GetLength(1), r2 = dst.GetLength(2), idx = 0;
                for (int k = 0; k < r2 && idx < buf.Length; k++)
                    for (int c = 0; c < r1 && idx < buf.Length; c++)
                        for (int r = 0; r < r0 && idx < buf.Length; r++)
                            dst.SetValue(conv(buf[idx++]), r, c, k);
            }
        }

        public static T[] SeqSliceFrom<T>(Array src, int startFlat0)
        {
            if (src == null) return new T[0];
            T[] full = SeqTo1D<T>(src);
            int s = Math.Max(0, Math.Min(startFlat0, full.Length));
            T[] res = new T[full.Length - s];
            Array.Copy(full, s, res, 0, res.Length);
            return res;
        }

        public static void SeqSliceBack<T>(Array dst, int startFlat0, T[] buf)
        {
            if (dst == null || buf == null) return;
            T[] full = SeqTo1D<T>(dst);
            int s = Math.Max(0, startFlat0);
            int count = Math.Min(buf.Length, Math.Max(0, full.Length - s));
            Array.Copy(buf, 0, full, s, count);
            SeqFrom1D(dst, full);
        }

        public static bool FortranStringEquals(string a, string b)
        {
            return string.Equals((a ?? string.Empty).TrimEnd(), (b ?? string.Empty).TrimEnd(), StringComparison.Ordinal);
        }

        public static string AssignFixedString(string value, int fixedLength)
        {
            string s = value ?? string.Empty;
            if (fixedLength <= 0) return s;
            if (s.Length > fixedLength) return s.Substring(0, fixedLength);
            return s.PadRight(fixedLength);
        }

        public static int FortranIndex(string str, string sub, bool back = false)
        {
            string s = str ?? string.Empty;
            string p = sub ?? string.Empty;
            int idx = back ? s.LastIndexOf(p, StringComparison.Ordinal) : s.IndexOf(p, StringComparison.Ordinal);
            return idx >= 0 ? (idx + 1) : 0;
        }

        public static int FortranScan(string str, string set, bool back = false)
        {
            string s = str ?? string.Empty;
            string chars = set ?? string.Empty;
            if (!back)
            {
                for (int i = 0; i < s.Length; i++) if (chars.IndexOf(s[i]) >= 0) return i + 1;
            }
            else
            {
                for (int i = s.Length - 1; i >= 0; i--) if (chars.IndexOf(s[i]) >= 0) return i + 1;
            }
            return 0;
        }

        public static int FortranVerify(string str, string set, bool back = false)
        {
            string s = str ?? string.Empty;
            string chars = set ?? string.Empty;
            if (!back)
            {
                for (int i = 0; i < s.Length; i++) if (chars.IndexOf(s[i]) < 0) return i + 1;
            }
            else
            {
                for (int i = s.Length - 1; i >= 0; i--) if (chars.IndexOf(s[i]) < 0) return i + 1;
            }
            return 0;
        }

        public static string FortranRepeat(string str, int ncopies)
        {
            if (ncopies <= 0 || string.IsNullOrEmpty(str)) return string.Empty;
            var sb = new System.Text.StringBuilder(str.Length * ncopies);
            for (int i = 0; i < ncopies; i++) sb.Append(str);
            return sb.ToString();
        }

        public static string[] CreateFixedStringArray(int d0, int charLength)
        {
            int n0 = Math.Max(0, d0);
            string fill = new string(' ', Math.Max(0, charLength));
            string[] arr = new string[n0];
            for (int i = 0; i < n0; i++) arr[i] = fill;
            return arr;
        }

        public static string[,] CreateFixedStringArray(int d0, int d1, int charLength)
        {
            int n0 = Math.Max(0, d0), n1 = Math.Max(0, d1);
            string fill = new string(' ', Math.Max(0, charLength));
            string[,] arr = new string[n0, n1];
            for (int i = 0; i < n0; i++)
                for (int j = 0; j < n1; j++)
                    arr[i, j] = fill;
            return arr;
        }

        public static string[,,] CreateFixedStringArray(int d0, int d1, int d2, int charLength)
        {
            int n0 = Math.Max(0, d0), n1 = Math.Max(0, d1), n2 = Math.Max(0, d2);
            string fill = new string(' ', Math.Max(0, charLength));
            string[,,] arr = new string[n0, n1, n2];
            for (int i = 0; i < n0; i++)
                for (int j = 0; j < n1; j++)
                    for (int k = 0; k < n2; k++)
                        arr[i, j, k] = fill;
            return arr;
        }

        public static string[,,,] CreateFixedStringArray(int d0, int d1, int d2, int d3, int charLength)
        {
            int n0 = Math.Max(0, d0), n1 = Math.Max(0, d1), n2 = Math.Max(0, d2), n3 = Math.Max(0, d3);
            string fill = new string(' ', Math.Max(0, charLength));
            string[,,,] arr = new string[n0, n1, n2, n3];
            for (int i = 0; i < n0; i++)
                for (int j = 0; j < n1; j++)
                    for (int k = 0; k < n2; k++)
                        for (int l = 0; l < n3; l++)
                            arr[i, j, k, l] = fill;
            return arr;
        }

        public static T[] CreateDefaultArray<T>(int d0, Func<T> factory)
        {
            int n0 = Math.Max(0, d0);
            T[] arr = new T[n0];
            for (int i = 0; i < n0; i++) arr[i] = factory();
            return arr;
        }

        public static T[,] CreateDefaultArray<T>(int d0, int d1, Func<T> factory)
        {
            int n0 = Math.Max(0, d0), n1 = Math.Max(0, d1);
            T[,] arr = new T[n0, n1];
            for (int i = 0; i < n0; i++)
                for (int j = 0; j < n1; j++)
                    arr[i, j] = factory();
            return arr;
        }

        public static T[,,] CreateDefaultArray<T>(int d0, int d1, int d2, Func<T> factory)
        {
            int n0 = Math.Max(0, d0), n1 = Math.Max(0, d1), n2 = Math.Max(0, d2);
            T[,,] arr = new T[n0, n1, n2];
            for (int i = 0; i < n0; i++)
                for (int j = 0; j < n1; j++)
                    for (int k = 0; k < n2; k++)
                        arr[i, j, k] = factory();
            return arr;
        }

        public static string GetSubstring(string source, int start1, int end1 = -1)
        {
            string s = source ?? string.Empty;
            int start0 = Math.Max(0, start1 - 1);
            if (end1 < 0) return start0 < s.Length ? s.Substring(start0) : string.Empty;
            int len = Math.Max(0, end1 - start1 + 1);
            if (len == 0) return string.Empty;
            if (s.Length < start0 + len) s = s.PadRight(start0 + len);
            return s.Substring(start0, len);
        }

        public static string SetSubstring(string target, int start1, int end1, string value, int fixedLength = -1)
        {
            string src = target ?? string.Empty;
            string val = value ?? string.Empty;
            int start0 = Math.Max(0, start1 - 1);
            int bufLen = fixedLength > 0
                ? Math.Max(fixedLength, start0)
                : Math.Max(src.Length, end1 > 0 ? end1 : start0 + val.Length);

            char[] buf = new char[bufLen];
            for (int i = 0; i < bufLen; i++) buf[i] = i < src.Length ? src[i] : ' ';

            int end0 = end1 > 0 ? Math.Min(end1, bufLen) : bufLen;
            for (int i = start0; i < end0; i++)
            {
                int vIdx = i - start0;
                buf[i] = vIdx < val.Length ? val[vIdx] : ' ';
            }
            return new string(buf);
        }

        public static T[] ImpliedDo<T>(int start, int end, int step, Func<int, T> selector)
        {
            int count = GetSliceCount(start, end, step);
            T[] result = new T[count];
            for (int idx = 0, i = start; idx < count; idx++, i += step) result[idx] = selector(i);
            return result;
        }

        public static T[] ConcatArrays<T>(params T[][] parts)
        {
            int total = 0;
            for (int i = 0; i < parts.Length; i++) if (parts[i] != null) total += parts[i].Length;
            T[] result = new T[total];
            int offset = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                Array.Copy(parts[i], 0, result, offset, parts[i].Length);
                offset += parts[i].Length;
            }
            return result;
        }

        public static object[] FlattenIo(params object[] items)
        {
            var list = new System.Collections.Generic.List<object>();
            if (items != null)
            {
                foreach (object item in items) AppendFlatIo(item, list);
            }
            return list.ToArray();
        }

        private static void AppendFlatIo(object item, System.Collections.Generic.List<object> dest)
        {
            if (item is Array)
            {
                foreach (object el in (Array)item) AppendFlatIo(el, dest);
            }
            else
            {
                dest.Add(item);
            }
        }

        public static T[] Reshape1D<T>(T[] src, int d0, T[] pad = null)
        {
            return Reshape1D<T>((Array)src, d0, (Array)pad);
        }

        public static T[,] Reshape2D<T>(T[] src, int d0, int d1, T[] pad = null)
        {
            return Reshape2D<T>((Array)src, d0, d1, (Array)pad);
        }

        public static T[,,] Reshape3D<T>(T[] src, int d0, int d1, int d2, T[] pad = null)
        {
            return Reshape3D<T>((Array)src, d0, d1, d2, (Array)pad);
        }

        public static T[] Reshape1D<T>(Array src, int d0, Array pad = null)
        {
            T[] res = new T[Math.Max(0, d0)];
            var flat = FlattenTyped<T>(src, pad);
            for (int i = 0; i < res.Length && i < flat.Length; i++) res[i] = flat[i];
            return res;
        }

        public static T[,] Reshape2D<T>(Array src, int d0, int d1, Array pad = null)
        {
            T[,] res = new T[Math.Max(0, d0), Math.Max(0, d1)];
            var flat = FlattenTyped<T>(src, pad);
            int idx = 0;
            for (int c = 0; c < d1; c++)
                for (int r = 0; r < d0; r++)
                    if (idx < flat.Length) res[r, c] = flat[idx++];
            return res;
        }

        public static T[,,] Reshape3D<T>(Array src, int d0, int d1, int d2, Array pad = null)
        {
            T[,,] res = new T[Math.Max(0, d0), Math.Max(0, d1), Math.Max(0, d2)];
            var flat = FlattenTyped<T>(src, pad);
            int idx = 0;
            for (int k = 0; k < d2; k++)
                for (int c = 0; c < d1; c++)
                    for (int r = 0; r < d0; r++)
                        if (idx < flat.Length) res[r, c, k] = flat[idx++];
            return res;
        }

        private static T[] FlattenTyped<T>(Array src, Array pad)
        {
            var list = new System.Collections.Generic.List<T>();
            if (src != null)
            {
                int rank = src.Rank;
                if (rank == 1)
                {
                    for (int i = 0; i < src.Length; i++) list.Add((T)Convert.ChangeType(src.GetValue(i), typeof(T)));
                }
                else if (rank == 2)
                {
                    int r0 = src.GetLength(0), r1 = src.GetLength(1);
                    for (int c = 0; c < r1; c++)
                        for (int r = 0; r < r0; r++)
                            list.Add((T)Convert.ChangeType(src.GetValue(r, c), typeof(T)));
                }
                else
                {
                    foreach (object v in src) list.Add((T)Convert.ChangeType(v, typeof(T)));
                }
            }
            if (pad != null && pad.Length > 0)
            {
                int pi = 0;
                while (list.Count < 1024 && pi < pad.Length)
                {
                    list.Add((T)Convert.ChangeType(pad.GetValue(pi++), typeof(T)));
                }
            }
            return list.ToArray();
        }

        public static int[] ArrayShape(Array a)
        {
            if (a == null) return new int[0];
            int[] s = new int[a.Rank];
            for (int i = 0; i < a.Rank; i++) s[i] = a.GetLength(i);
            return s;
        }

                public static TOut[] ElementalMap<TIn, TOut>(TIn[] source, Func<TIn, TOut> func)
        {
            if (source == null) return null;
            TOut[] result = new TOut[source.Length];
            for (int i = 0; i < source.Length; i++) result[i] = func(source[i]);
            return result;
        }

        public static TOut[,] ElementalMap<TIn, TOut>(TIn[,] source, Func<TIn, TOut> func)
        {
            if (source == null) return null;
            int d0 = source.GetLength(0), d1 = source.GetLength(1);
            TOut[,] result = new TOut[d0, d1];
            for (int i = 0; i < d0; i++)
                for (int j = 0; j < d1; j++)
                    result[i, j] = func(source[i, j]);
            return result;
        }

        public static void ArrayFill<T>(T[] arr, T val) { if (arr != null) for (int i = 0; i < arr.Length; i++) arr[i] = val; }
        public static void ArrayFill<T>(T[,] arr, T val) { if (arr != null) { int r = arr.GetLength(0), c = arr.GetLength(1); for (int i = 0; i < r; i++) for (int j = 0; j < c; j++) arr[i, j] = val; } }
        public static void ArrayFill<T>(T[,,] arr, T val) { if (arr != null) { int r = arr.GetLength(0), c = arr.GetLength(1), d = arr.GetLength(2); for (int i = 0; i < r; i++) for (int j = 0; j < c; j++) for (int k = 0; k < d; k++) arr[i, j, k] = val; } }
        public static void ArrayFill<T>(T[,,,] arr, T val) { if (arr != null) { int r = arr.GetLength(0), c = arr.GetLength(1), d = arr.GetLength(2), e = arr.GetLength(3); for (int i = 0; i < r; i++) for (int j = 0; j < c; j++) for (int k = 0; k < d; k++) for (int l = 0; l < e; l++) arr[i, j, k, l] = val; } }
        public static void ArrayFill<T>(T[,,,,] arr, T val) { if (arr != null) { int d0 = arr.GetLength(0), d1 = arr.GetLength(1), d2 = arr.GetLength(2), d3 = arr.GetLength(3), d4 = arr.GetLength(4); for (int i = 0; i < d0; i++) for (int j = 0; j < d1; j++) for (int k = 0; k < d2; k++) for (int l = 0; l < d3; l++) for (int m = 0; m < d4; m++) arr[i, j, k, l, m] = val; } }
        public static void ClearArray(Array arr) { if (arr != null) Array.Clear(arr, 0, arr.Length); }
        public static void ClearArray<T>(DualRankArray<T> arr) { if (arr != null) arr.Clear(); }
        public static int[] ArrayMaxLoc(float[,,] arr) { int b0 = 0, b1 = 0, b2 = 0; float m = float.NegativeInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int k = 0; k < r2; k++) for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (arr[i, j, k] > m) { m = arr[i, j, k]; b0 = i; b1 = j; b2 = k; } return new int[] { b0 + 1, b1 + 1, b2 + 1 }; }
        public static int[] ArrayMinLoc(float[,,] arr) { int b0 = 0, b1 = 0, b2 = 0; float m = float.PositiveInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int k = 0; k < r2; k++) for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (arr[i, j, k] < m) { m = arr[i, j, k]; b0 = i; b1 = j; b2 = k; } return new int[] { b0 + 1, b1 + 1, b2 + 1 }; }
        public static float[,] ArrayMaxDim(float[,,] arr, int dim) { int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); if (dim == 1) { var r = new float[r1, r2]; for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) { float m = float.NegativeInfinity; for (int i = 0; i < r0; i++) if (arr[i, j, k] > m) m = arr[i, j, k]; r[j, k] = m; } return r; } if (dim == 2) { var r = new float[r0, r2]; for (int i = 0; i < r0; i++) for (int k = 0; k < r2; k++) { float m = float.NegativeInfinity; for (int j = 0; j < r1; j++) if (arr[i, j, k] > m) m = arr[i, j, k]; r[i, k] = m; } return r; } { var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) { float m = float.NegativeInfinity; for (int k = 0; k < r2; k++) if (arr[i, j, k] > m) m = arr[i, j, k]; r[i, j] = m; } return r; } }
        public static float[,] ArrayMinDim(float[,,] arr, int dim) { int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); if (dim == 1) { var r = new float[r1, r2]; for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) { float m = float.PositiveInfinity; for (int i = 0; i < r0; i++) if (arr[i, j, k] < m) m = arr[i, j, k]; r[j, k] = m; } return r; } if (dim == 2) { var r = new float[r0, r2]; for (int i = 0; i < r0; i++) for (int k = 0; k < r2; k++) { float m = float.PositiveInfinity; for (int j = 0; j < r1; j++) if (arr[i, j, k] < m) m = arr[i, j, k]; r[i, k] = m; } return r; } { var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) { float m = float.PositiveInfinity; for (int k = 0; k < r2; k++) if (arr[i, j, k] < m) m = arr[i, j, k]; r[i, j] = m; } return r; } }
        public static float[,] ArraySumDim(float[,,] arr, int dim) { int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); if (dim == 1) { var r = new float[r1, r2]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) r[j, k] += arr[i, j, k]; return r; } if (dim == 2) { var r = new float[r0, r2]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) r[i, k] += arr[i, j, k]; return r; } { var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) r[i, j] += arr[i, j, k]; return r; } }
        public static int[] ArraySumDim(int[,] arr, int dim) { int r0 = arr.GetLength(0), r1 = arr.GetLength(1); if (dim == 1) { var r = new int[r1]; for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) r[j] += arr[i, j]; return r; } { var r = new int[r0]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i] += arr[i, j]; return r; } }
        public static int[] ArrayMinDim(int[,] arr, int dim) { int r0 = arr.GetLength(0), r1 = arr.GetLength(1); if (dim == 1) { var r = new int[r1]; for (int j = 0; j < r1; j++) { int m = int.MaxValue; for (int i = 0; i < r0; i++) if (arr[i, j] < m) m = arr[i, j]; r[j] = m; } return r; } { var r = new int[r0]; for (int i = 0; i < r0; i++) { int m = int.MaxValue; for (int j = 0; j < r1; j++) if (arr[i, j] < m) m = arr[i, j]; r[i] = m; } return r; } }
        public static bool[,] ArrayLtMask(int[,] a, int b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] < b; return r; }
        public static bool[,] ArrayLeMask(int[,] a, int b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] <= b; return r; }
        public static bool[,] ArrayGtMask(int[,] a, int b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] > b; return r; }
        public static bool[,] ArrayGeMask(int[,] a, int b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] >= b; return r; }
        public static float[] ArraySub(int[] a, float[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b[i]; return r; }
        public static float[] ArraySub(float[] a, int[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b[i]; return r; }
        public static float[] ArrayMul(int[] a, float[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b[i]; return r; }
        public static float[] ArrayMul(float[] a, int[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b[i]; return r; }
        public static float[] ArrayDiv(int[] a, float[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b[i]; return r; }
        public static float[] ArrayDiv(float[] a, int[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b[i]; return r; }
        public static int[] CopyOrAssign(int[] target, float[] source) { if (source == null) return null; int[] r = (target != null && target.Length == source.Length) ? target : new int[source.Length]; for (int i = 0; i < source.Length; i++) r[i] = (int)source[i]; return r; }
        public static int[] CopyOrAssign(int[] target, double[] source) { if (source == null) return null; int[] r = (target != null && target.Length == source.Length) ? target : new int[source.Length]; for (int i = 0; i < source.Length; i++) r[i] = (int)source[i]; return r; }
        public static bool[] CopyOrAssign(bool[] target, float[] source) { if (source == null) return null; bool[] r = (target != null && target.Length == source.Length) ? target : new bool[source.Length]; for (int i = 0; i < source.Length; i++) r[i] = source[i] != 0.0f; return r; }
        public static bool[] CopyOrAssign(bool[] target, double[] source) { if (source == null) return null; bool[] r = (target != null && target.Length == source.Length) ? target : new bool[source.Length]; for (int i = 0; i < source.Length; i++) r[i] = source[i] != 0.0; return r; }
        public static bool[] CopyOrAssign(bool[] target, int[] source) { if (source == null) return null; bool[] r = (target != null && target.Length == source.Length) ? target : new bool[source.Length]; for (int i = 0; i < source.Length; i++) r[i] = source[i] != 0; return r; }
        public static int[,] ArrayNeg(int[,] a) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new int[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = -a[i, j]; return r; }
        public static int[,] ArrayAdd(int[,] a, int[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new int[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] + b[i, j]; return r; }
        public static int[,] ArraySub(int[,] a, int[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new int[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] - b[i, j]; return r; }
        public static int[,] ArrayMul(int[,] a, int[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new int[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] * b[i, j]; return r; }
        public static int[,] ArrayDiv(int[,] a, int[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new int[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] / b[i, j]; return r; }
        public static int ArrayProduct(int[,] arr) { int p = 1; foreach (int v in arr) p *= v; return p; }
        public static int[] ArrayMaxLoc(int[,] arr, bool[,] mask) { int b0 = -1, b1 = -1, m = int.MinValue, r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (mask[i, j] && arr[i, j] > m) { m = arr[i, j]; b0 = i; b1 = j; } return new int[] { b0 + 1, b1 + 1 }; }
        public static int[] ArrayMinLoc(int[,] arr, bool[,] mask) { int b0 = -1, b1 = -1, m = int.MaxValue, r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (mask[i, j] && arr[i, j] < m) { m = arr[i, j]; b0 = i; b1 = j; } return new int[] { b0 + 1, b1 + 1 }; }

        public static T[] CopyOrAssign<T>(T[] target, T[] source)
        {
            if (source == null) return null;
            if (target == null || target.Length != source.Length) return (T[])source.Clone();
            Array.Copy(source, target, source.Length);
            return target;
        }
        public static double[] CopyOrAssign(double[] target, int[] source) { if (source == null) return null; double[] r = (target != null && target.Length == source.Length) ? target : new double[source.Length]; for (int i = 0; i < source.Length; i++) r[i] = source[i]; return r; }
        public static float[] CopyOrAssign(float[] target, int[] source) { if (source == null) return null; float[] r = (target != null && target.Length == source.Length) ? target : new float[source.Length]; for (int i = 0; i < source.Length; i++) r[i] = source[i]; return r; }
        public static double[] CopyOrAssign(double[] target, float[] source) { if (source == null) return null; double[] r = (target != null && target.Length == source.Length) ? target : new double[source.Length]; for (int i = 0; i < source.Length; i++) r[i] = source[i]; return r; }
        public static T[,] CopyOrAssign<T>(T[,] target, T[,] source)
        {
            if (source == null) return null;
            if (target == null || target.GetLength(0) != source.GetLength(0) || target.GetLength(1) != source.GetLength(1)) return (T[,])source.Clone();
            Array.Copy(source, target, source.Length);
            return target;
        }
        public static double[,] CopyOrAssign(double[,] target, int[,] source) { if (source == null) return null; int r0 = source.GetLength(0), r1 = source.GetLength(1); double[,] res = (target != null && target.GetLength(0) == r0 && target.GetLength(1) == r1) ? target : new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) res[i, j] = source[i, j]; return res; }
        public static float[,] CopyOrAssign(float[,] target, int[,] source) { if (source == null) return null; int r0 = source.GetLength(0), r1 = source.GetLength(1); float[,] res = (target != null && target.GetLength(0) == r0 && target.GetLength(1) == r1) ? target : new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) res[i, j] = source[i, j]; return res; }
        public static T[,,] CopyOrAssign<T>(T[,,] target, T[,,] source)
        {
            if (source == null) return null;
            if (target == null || target.GetLength(0) != source.GetLength(0) || target.GetLength(1) != source.GetLength(1) || target.GetLength(2) != source.GetLength(2)) return (T[,,])source.Clone();
            Array.Copy(source, target, source.Length);
            return target;
        }
        public static T[,,,] CopyOrAssign<T>(T[,,,] target, T[,,,] source)
        {
            if (source == null) return null;
            if (target == null || target.Length != source.Length) return (T[,,,])source.Clone();
            Array.Copy(source, target, source.Length);
            return target;
        }
        public static T[,,,,] CopyOrAssign<T>(T[,,,,] target, T[,,,,] source)
        {
            if (source == null) return null;
            if (target == null || target.Length != source.Length) return (T[,,,,])source.Clone();
            Array.Copy(source, target, source.Length);
            return target;
        }

        public static T[] Slice1D<T>(T[] arr, int start0, int end0, int step = 1)
        {
            int count = GetSliceCount(start0, end0, step);
            T[] result = new T[count];
            for (int i = 0, idx = start0; i < count; i++, idx += step) result[i] = arr[idx];
            return result;
        }

        public static T[] SliceRow<T>(T[,] arr, int row0, int colStart0, int colEnd0, int colStep = 1)
        {
            int count = GetSliceCount(colStart0, colEnd0, colStep);
            T[] result = new T[count];
            for (int j = 0, c = colStart0; j < count; j++, c += colStep) result[j] = arr[row0, c];
            return result;
        }

        public static T[] SliceCol<T>(T[,] arr, int rowStart0, int rowEnd0, int col0, int rowStep = 1)
        {
            int count = GetSliceCount(rowStart0, rowEnd0, rowStep);
            T[] result = new T[count];
            for (int i = 0, r = rowStart0; i < count; i++, r += rowStep) result[i] = arr[r, col0];
            return result;
        }

        public static T[,] Slice2D<T>(T[,] arr, int rStart0, int rEnd0, int cStart0, int cEnd0, int rStep = 1, int cStep = 1)
        {
            int rows = GetSliceCount(rStart0, rEnd0, rStep);
            int cols = GetSliceCount(cStart0, cEnd0, cStep);
            T[,] result = new T[rows, cols];
            for (int i = 0, r = rStart0; i < rows; i++, r += rStep)
                for (int j = 0, c = cStart0; j < cols; j++, c += cStep)
                    result[i, j] = arr[r, c];
            return result;
        }

        public static T[] Slice3DTo1D<T>(T[,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2)
        {
            var list = new System.Collections.Generic.List<T>();
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2);
            for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                        list.Add(arr[v0, v1, v2]);
            return list.ToArray();
        }

        public static T[,] Slice3DTo2D<T>(T[,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2);
            if (c2 == 1)
            {
                T[,] res = new T[c0, c1];
                for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                    for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                        res[i, j] = arr[v0, v1, s2];
                return res;
            }
            if (c1 == 1)
            {
                T[,] res = new T[c0, c2];
                for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        res[i, k] = arr[v0, s1, v2];
                return res;
            }
            T[,] res0 = new T[c1, c2];
            for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                    res0[j, k] = arr[s0, v1, v2];
            return res0;
        }

        public static T[,,] Slice3D<T>(T[,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2);
            T[,,] res = new T[c0, c1, c2];
            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        res[i, j, k] = arr[v0, v1, v2];
            return res;
        }

        public static T[] Slice4DTo1D<T>(T[,,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3)
        {
            var list = new System.Collections.Generic.List<T>();
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), c3 = GetSliceCount(s3, e3, st3);
            for (int l = 0, v3 = s3; l < c3; l++, v3 += st3)
                for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                    for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                        for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                            list.Add(arr[v0, v1, v2, v3]);
            return list.ToArray();
        }

        public static T[,] Slice4DTo2D<T>(T[,,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3)
        {
            T[] flat = Slice4DTo1D(arr, s0, e0, st0, s1, e1, st1, s2, e2, st2, s3, e3, st3);
            int[] cs = { GetSliceCount(s0, e0, st0), GetSliceCount(s1, e1, st1), GetSliceCount(s2, e2, st2), GetSliceCount(s3, e3, st3) };
            int d0 = -1, d1 = -1;
            foreach (int c in cs) if (c != 1) { if (d0 < 0) d0 = c; else { d1 = c; break; } }
            if (d0 < 0) d0 = 1; if (d1 < 0) d1 = 1;
            T[,] res = new T[d0, d1]; int idx = 0;
            for (int c = 0; c < d1; c++) for (int r = 0; r < d0; r++) if (idx < flat.Length) res[r, c] = flat[idx++];
            return res;
        }

        public static T[,,] Slice4DTo3D<T>(T[,,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3)
        {
            T[] flat = Slice4DTo1D(arr, s0, e0, st0, s1, e1, st1, s2, e2, st2, s3, e3, st3);
            int[] cs = { GetSliceCount(s0, e0, st0), GetSliceCount(s1, e1, st1), GetSliceCount(s2, e2, st2), GetSliceCount(s3, e3, st3) };
            int d0 = -1, d1 = -1, d2 = -1;
            foreach (int c in cs) if (c != 1) { if (d0 < 0) d0 = c; else if (d1 < 0) d1 = c; else { d2 = c; break; } }
            if (d0 < 0) d0 = 1; if (d1 < 0) d1 = 1; if (d2 < 0) d2 = 1;
            T[,,] res = new T[d0, d1, d2]; int idx = 0;
            for (int k = 0; k < d2; k++) for (int c = 0; c < d1; c++) for (int r = 0; r < d0; r++) if (idx < flat.Length) res[r, c, k] = flat[idx++];
            return res;
        }

        public static T[,,,] Slice4D<T>(T[,,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), c3 = GetSliceCount(s3, e3, st3);
            T[,,,] res = new T[c0, c1, c2, c3];
            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        for (int l = 0, v3 = s3; l < c3; l++, v3 += st3)
                            res[i, j, k, l] = arr[v0, v1, v2, v3];
            return res;
        }

        public static T[] Slice5DTo1D<T>(T[,,,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, int s4, int e4, int st4)
        {
            var list = new System.Collections.Generic.List<T>();
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), c3 = GetSliceCount(s3, e3, st3), c4 = GetSliceCount(s4, e4, st4);
            for (int m = 0, v4 = s4; m < c4; m++, v4 += st4)
                for (int l = 0, v3 = s3; l < c3; l++, v3 += st3)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                                list.Add(arr[v0, v1, v2, v3, v4]);
            return list.ToArray();
        }

        public static T[,] Slice5DTo2D<T>(T[,,,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, int s4, int e4, int st4)
        {
            T[] flat = Slice5DTo1D(arr, s0, e0, st0, s1, e1, st1, s2, e2, st2, s3, e3, st3, s4, e4, st4);
            int[] cs = { GetSliceCount(s0, e0, st0), GetSliceCount(s1, e1, st1), GetSliceCount(s2, e2, st2), GetSliceCount(s3, e3, st3), GetSliceCount(s4, e4, st4) };
            int d0 = -1, d1 = -1;
            foreach (int c in cs) if (c != 1) { if (d0 < 0) d0 = c; else { d1 = c; break; } }
            if (d0 < 0) d0 = 1; if (d1 < 0) d1 = 1;
            T[,] res = new T[d0, d1]; int idx = 0;
            for (int c = 0; c < d1; c++) for (int r = 0; r < d0; r++) if (idx < flat.Length) res[r, c] = flat[idx++];
            return res;
        }

        public static T[,,] Slice5DTo3D<T>(T[,,,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, int s4, int e4, int st4)
        {
            T[] flat = Slice5DTo1D(arr, s0, e0, st0, s1, e1, st1, s2, e2, st2, s3, e3, st3, s4, e4, st4);
            int[] cs = { GetSliceCount(s0, e0, st0), GetSliceCount(s1, e1, st1), GetSliceCount(s2, e2, st2), GetSliceCount(s3, e3, st3), GetSliceCount(s4, e4, st4) };
            int d0 = -1, d1 = -1, d2 = -1;
            foreach (int c in cs) if (c != 1) { if (d0 < 0) d0 = c; else if (d1 < 0) d1 = c; else { d2 = c; break; } }
            if (d0 < 0) d0 = 1; if (d1 < 0) d1 = 1; if (d2 < 0) d2 = 1;
            T[,,] res = new T[d0, d1, d2]; int idx = 0;
            for (int k = 0; k < d2; k++) for (int c = 0; c < d1; c++) for (int r = 0; r < d0; r++) if (idx < flat.Length) res[r, c, k] = flat[idx++];
            return res;
        }

        public static T[,,,] Slice5DTo4D<T>(T[,,,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, int s4, int e4, int st4)
        {
            T[] flat = Slice5DTo1D(arr, s0, e0, st0, s1, e1, st1, s2, e2, st2, s3, e3, st3, s4, e4, st4);
            int[] cs = { GetSliceCount(s0, e0, st0), GetSliceCount(s1, e1, st1), GetSliceCount(s2, e2, st2), GetSliceCount(s3, e3, st3), GetSliceCount(s4, e4, st4) };
            int d0 = -1, d1 = -1, d2 = -1, d3 = -1;
            foreach (int c in cs) if (c != 1) { if (d0 < 0) d0 = c; else if (d1 < 0) d1 = c; else if (d2 < 0) d2 = c; else { d3 = c; break; } }
            if (d0 < 0) d0 = 1; if (d1 < 0) d1 = 1; if (d2 < 0) d2 = 1; if (d3 < 0) d3 = 1;
            T[,,,] res = new T[d0, d1, d2, d3]; int idx = 0;
            for (int l = 0; l < d3; l++) for (int k = 0; k < d2; k++) for (int c = 0; c < d1; c++) for (int r = 0; r < d0; r++) if (idx < flat.Length) res[r, c, k, l] = flat[idx++];
            return res;
        }

        public static T[,,,,] Slice5D<T>(T[,,,,] arr, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, int s4, int e4, int st4)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), c3 = GetSliceCount(s3, e3, st3), c4 = GetSliceCount(s4, e4, st4);
            T[,,,,] res = new T[c0, c1, c2, c3, c4];
            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        for (int l = 0, v3 = s3; l < c3; l++, v3 += st3)
                            for (int m = 0, v4 = s4; m < c4; m++, v4 += st4)
                                res[i, j, k, l, m] = arr[v0, v1, v2, v3, v4];
            return res;
        }

        public static void SetSlice1D<T>(T[] target, int start0, int end0, T value, int step = 1)
        {
            int count = GetSliceCount(start0, end0, step);
            for (int i = 0, idx = start0; i < count; i++, idx += step) target[idx] = value;
        }

        public static void SetSlice1D<T>(T[] target, int start0, int end0, T[] values, int step = 1)
        {
            int count = GetSliceCount(start0, end0, step);
            for (int i = 0, idx = start0; i < count; i++, idx += step) target[idx] = values[i];
        }

        public static void SetSliceRow<T>(T[,] target, int row0, int colStart0, int colEnd0, T value, int colStep = 1)
        {
            int count = GetSliceCount(colStart0, colEnd0, colStep);
            for (int j = 0, c = colStart0; j < count; j++, c += colStep) target[row0, c] = value;
        }

        public static void SetSliceRow<T>(T[,] target, int row0, int colStart0, int colEnd0, T[] values, int colStep = 1)
        {
            int count = GetSliceCount(colStart0, colEnd0, colStep);
            for (int j = 0, c = colStart0; j < count; j++, c += colStep) target[row0, c] = values[j];
        }

        public static void SetSliceCol<T>(T[,] target, int rowStart0, int rowEnd0, int col0, T value, int rowStep = 1)
        {
            int count = GetSliceCount(rowStart0, rowEnd0, rowStep);
            for (int i = 0, r = rowStart0; i < count; i++, r += rowStep) target[r, col0] = value;
        }

        public static void SetSliceCol<T>(T[,] target, int rowStart0, int rowEnd0, int col0, T[] values, int rowStep = 1)
        {
            int count = GetSliceCount(rowStart0, rowEnd0, rowStep);
            for (int i = 0, r = rowStart0; i < count; i++, r += rowStep) target[r, col0] = values[i];
        }

        public static void SetSlice2D<T>(T[,] target, int rStart0, int rEnd0, int cStart0, int cEnd0, T value, int rStep = 1, int cStep = 1)
        {
            int rows = GetSliceCount(rStart0, rEnd0, rStep);
            int cols = GetSliceCount(cStart0, cEnd0, cStep);
            for (int i = 0, r = rStart0; i < rows; i++, r += rStep)
                for (int j = 0, c = cStart0; j < cols; j++, c += cStep)
                    target[r, c] = value;
        }

        public static void SetSlice2D<T>(T[,] target, int rStart0, int rEnd0, int cStart0, int cEnd0, T[,] values, int rStep = 1, int cStep = 1)
        {
            int rows = GetSliceCount(rStart0, rEnd0, rStep);
            int cols = GetSliceCount(cStart0, cEnd0, cStep);
            for (int i = 0, r = rStart0; i < rows; i++, r += rStep)
                for (int j = 0, c = cStart0; j < cols; j++, c += cStep)
                    target[r, c] = values[i, j];
        }

        public static void SetSlice3D<T>(T[,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, T value)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2);
            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        target[v0, v1, v2] = value;
        }

        public static void SetSlice3D<T>(T[,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, T[] values)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), idx = 0;
            for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                        target[v0, v1, v2] = values[idx++];
        }

        public static void SetSlice3D<T>(T[,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, T[,] values)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2);
            if (c2 == 1)
            {
                for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                    for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                        target[v0, v1, s2] = values[i, j];
            }
            else if (c1 == 1)
            {
                for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        target[v0, s1, v2] = values[i, k];
            }
            else
            {
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        target[s0, v1, v2] = values[j, k];
            }
        }

        public static void SetSlice3D<T>(T[,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, T[,,] values)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2);
            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        target[v0, v1, v2] = values[i, j, k];
        }

        public static void SetSlice4D<T>(T[,,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, T value)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), c3 = GetSliceCount(s3, e3, st3);
            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        for (int l = 0, v3 = s3; l < c3; l++, v3 += st3)
                            target[v0, v1, v2, v3] = value;
        }

        public static void SetSlice4D<T>(T[,,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, T[] values)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), c3 = GetSliceCount(s3, e3, st3), idx = 0;
            for (int l = 0, v3 = s3; l < c3; l++, v3 += st3)
                for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                    for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                        for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                            if (idx < values.Length) target[v0, v1, v2, v3] = values[idx++];
        }

        public static void SetSlice4D<T>(T[,,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, T[,,,] values)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), c3 = GetSliceCount(s3, e3, st3);
            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        for (int l = 0, v3 = s3; l < c3; l++, v3 += st3)
                            target[v0, v1, v2, v3] = values[i, j, k, l];
        }

        public static void SetSlice5D<T>(T[,,,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, int s4, int e4, int st4, T value)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), c3 = GetSliceCount(s3, e3, st3), c4 = GetSliceCount(s4, e4, st4);
            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        for (int l = 0, v3 = s3; l < c3; l++, v3 += st3)
                            for (int m = 0, v4 = s4; m < c4; m++, v4 += st4)
                                target[v0, v1, v2, v3, v4] = value;
        }

        public static void SetSlice5D<T>(T[,,,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, int s4, int e4, int st4, T[] values)
        {
            int c0 = GetSliceCount(s0, e0, st0), c1 = GetSliceCount(s1, e1, st1), c2 = GetSliceCount(s2, e2, st2), c3 = GetSliceCount(s3, e3, st3), c4 = GetSliceCount(s4, e4, st4), idx = 0;
            for (int m = 0, v4 = s4; m < c4; m++, v4 += st4)
                for (int l = 0, v3 = s3; l < c3; l++, v3 += st3)
                    for (int k = 0, v2 = s2; k < c2; k++, v2 += st2)
                        for (int j = 0, v1 = s1; j < c1; j++, v1 += st1)
                            for (int i = 0, v0 = s0; i < c0; i++, v0 += st0)
                                if (idx < values.Length) target[v0, v1, v2, v3, v4] = values[idx++];
        }

        public static void SetSlice5D<T>(T[,,,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, int s4, int e4, int st4, Array values)
        {
            T[] flat = SeqTo1D<T>(values);
            SetSlice5D(target, s0, e0, st0, s1, e1, st1, s2, e2, st2, s3, e3, st3, s4, e4, st4, flat);
        }

        public static T[,] SeqTo2D<T>(Array src)
        {
            T[] flat = SeqTo1D<T>(src);
            if (flat == null) return null;
            if (src.Rank == 2 && src is T[,]) return (T[,])((T[,])src).Clone();
            int d0 = src.Rank >= 2 ? src.GetLength(0) : Math.Max(1, flat.Length);
            int d1 = src.Rank >= 2 ? src.GetLength(1) : 1;
            T[,] res = new T[d0, d1];
            int idx = 0;
            for (int c = 0; c < d1 && idx < flat.Length; c++)
                for (int r = 0; r < d0 && idx < flat.Length; r++)
                    res[r, c] = flat[idx++];
            return res;
        }
        public static void SeqFrom2D<T>(Array dst, T[,] buf) { if (dst != null && buf != null) SeqFrom1D(dst, SeqTo1D<T>(buf)); }
        public static T[,,] SeqTo3D<T>(Array src)
        {
            T[] flat = SeqTo1D<T>(src);
            if (flat == null) return null;
            if (src.Rank == 3 && src is T[,,]) return (T[,,])((T[,,])src).Clone();
            int d0 = src.Rank >= 3 ? src.GetLength(0) : Math.Max(1, flat.Length);
            int d1 = src.Rank >= 3 ? src.GetLength(1) : 1;
            int d2 = src.Rank >= 3 ? src.GetLength(2) : 1;
            T[,,] res = new T[d0, d1, d2];
            int idx = 0;
            for (int k = 0; k < d2 && idx < flat.Length; k++)
                for (int c = 0; c < d1 && idx < flat.Length; c++)
                    for (int r = 0; r < d0 && idx < flat.Length; r++)
                        res[r, c, k] = flat[idx++];
            return res;
        }
        public static T[,,,] SeqTo4D<T>(Array src)
        {
            T[] flat = SeqTo1D<T>(src);
            if (flat == null) return null;
            if (src.Rank == 4 && src is T[,,,]) return (T[,,,])((T[,,,])src).Clone();
            T[,,,] res = new T[Math.Max(1, flat.Length), 1, 1, 1];
            for (int i = 0; i < flat.Length; i++) res[i, 0, 0, 0] = flat[i];
            return res;
        }

        public static bool[] ArrayEqMask(string[] a, string b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = FortranStringEquals(a[i], b); return r; }
        public static bool[] ArrayEqMask(string a, string[] b) { return ArrayEqMask(b, a); }
        public static bool[] ArrayEqMask(string[] a, string[] b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = FortranStringEquals(a[i], b[i]); return r; }
        public static bool[] ArrayNeMask(string[] a, string b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = !FortranStringEquals(a[i], b); return r; }
        public static bool[] ArrayNeMask(string a, string[] b) { return ArrayNeMask(b, a); }
        public static bool[] ArrayNeMask(string[] a, string[] b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = !FortranStringEquals(a[i], b[i]); return r; }

        // Whole-array elementwise math, comparisons & reductions
        public static double[] ArrayAdd(double[] a, double[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b[i]; return r; }
        public static double[] ArrayAdd(double[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b; return r; }
        public static double[] ArrayAdd(double a, double[] b) { var r = new double[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a + b[i]; return r; }
        public static float[] ArrayAdd(float[] a, float b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b; return r; }
        public static double[] ArraySub(double[] a, double[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b[i]; return r; }
        public static double[] ArraySub(double[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b; return r; }
        public static double[] ArraySub(double a, double[] b) { var r = new double[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a - b[i]; return r; }
        public static double[] ArrayMul(double[] a, double[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b[i]; return r; }
        public static double[] ArrayMul(double[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b; return r; }
        public static double[] ArrayMul(double a, double[] b) { var r = new double[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a * b[i]; return r; }
        public static float[] ArrayMul(float[] a, double b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = (float)(a[i] * b); return r; }
        public static double[] ArrayDiv(double[] a, double[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b[i]; return r; }
        public static double[] ArrayDiv(double[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b; return r; }
        public static double[,] ArrayDiv(double[,] a, double[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] / b[i, j]; return r; }
        public static float[,] ArrayDiv(float[,] a, float[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] / b[i, j]; return r; }
        public static double[] ArrayNeg(double[] a) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = -a[i]; return r; }
        public static double[] ArrayAbs(double[] a) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = Math.Abs(a[i]); return r; }
        public static double[,] ArrayAbs(double[,] a) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = Math.Abs(a[i, j]); return r; }
        public static float[,] ArrayAbs(float[,] a) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = Math.Abs(a[i, j]); return r; }
        public static double[] ArrayMap(double[] a, Func<double, double> fn) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = fn(a[i]); return r; }
        public static double[] ArrayPow(double[] a, double p) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = Math.Pow(a[i], p); return r; }

        public static bool[] ArrayEqMask<T>(T[] a, T b) { var r = new bool[a.Length]; var cmp = System.Collections.Generic.EqualityComparer<T>.Default; for (int i = 0; i < a.Length; i++) r[i] = cmp.Equals(a[i], b); return r; }
        public static bool[] ArrayEqMask<T>(T a, T[] b) { return ArrayEqMask(b, a); }
        public static bool[] ArrayEqMask<T>(T[] a, T[] b) { var r = new bool[a.Length]; var cmp = System.Collections.Generic.EqualityComparer<T>.Default; for (int i = 0; i < a.Length; i++) r[i] = cmp.Equals(a[i], b[i]); return r; }
        public static bool[] ArrayNeMask<T>(T[] a, T b) { var r = new bool[a.Length]; var cmp = System.Collections.Generic.EqualityComparer<T>.Default; for (int i = 0; i < a.Length; i++) r[i] = !cmp.Equals(a[i], b); return r; }
        public static bool[,] ArrayNeMask<T>(T[,] a, T b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; var cmp = System.Collections.Generic.EqualityComparer<T>.Default; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = !cmp.Equals(a[i, j], b); return r; }
        public static bool[] ArrayLtMask(int[] a, int b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] < b; return r; }
        public static bool[] ArrayLtMask(double[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] < b; return r; }
        public static bool[,] ArrayLtMask(double[,] a, double[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] < b[i, j]; return r; }
        public static bool[] ArrayLeMask(int[] a, int b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] <= b; return r; }
        public static bool[] ArrayLeMask(double[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] <= b; return r; }
        public static bool[] ArrayGtMask(int[] a, int b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] > b; return r; }
        public static bool[] ArrayGtMask(double[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] > b; return r; }
        public static bool[,] ArrayGtMask(double[,] a, double[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] > b[i, j]; return r; }
        public static bool[] ArrayGeMask(int[] a, int b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] >= b; return r; }
        public static bool[] ArrayGeMask(double[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] >= b; return r; }
        public static bool[] ArrayAnd(bool[] a, bool[] b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] && b[i]; return r; }
        public static bool[] ArrayOr(bool[] a, bool[] b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] || b[i]; return r; }
        public static bool[] ArrayNot(bool[] a) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = !a[i]; return r; }

        public static bool ArrayAny(Array mask) { if (mask == null) return false; foreach (bool b in mask) if (b) return true; return false; }
        public static bool ArrayAll(Array mask) { if (mask == null) return false; foreach (bool b in mask) if (!b) return false; return true; }
        public static int ArrayCount(Array mask) { if (mask == null) return 0; int c = 0; foreach (bool b in mask) if (b) c++; return c; }

        public static T[,] Transpose<T>(T[,] mat)
        {
            int r = mat.GetLength(0), c = mat.GetLength(1);
            T[,] res = new T[c, r];
            for (int i = 0; i < r; i++) for (int j = 0; j < c; j++) res[j, i] = mat[i, j];
            return res;
        }

        public static double[,] MatMul(double[,] a, double[,] b)
        {
            int m = a.GetLength(0), k = a.GetLength(1), n = b.GetLength(1);
            double[,] res = new double[m, n];
            for (int i = 0; i < m; i++)
                for (int p = 0; p < k; p++)
                    for (int j = 0; j < n; j++)
                        res[i, j] += a[i, p] * b[p, j];
            return res;
        }

        public static double[] MatMul(double[,] a, double[] x)
        {
            int m = a.GetLength(0), k = a.GetLength(1);
            double[] res = new double[m];
            for (int i = 0; i < m; i++)
                for (int p = 0; p < k; p++)
                    res[i] += a[i, p] * x[p];
            return res;
        }

        public static float[] MatMul(float[,] a, float[] x)
        {
            int m = a.GetLength(0), k = a.GetLength(1);
            float[] res = new float[m];
            for (int i = 0; i < m; i++)
                for (int p = 0; p < k; p++)
                    res[i] += a[i, p] * x[p];
            return res;
        }

        public static double ArraySum(double[] arr) { double s = 0.0; for (int i = 0; i < arr.Length; i++) s += arr[i]; return s; }
        public static float ArraySum(float[] arr) { float s = 0.0f; for (int i = 0; i < arr.Length; i++) s += arr[i]; return s; }
        public static int ArraySum(int[] arr) { int s = 0; for (int i = 0; i < arr.Length; i++) s += arr[i]; return s; }
        public static double ArraySum(double[,] arr) { double s = 0.0; foreach (double v in arr) s += v; return s; }
        public static float ArraySum(float[,] arr) { float s = 0.0f; foreach (float v in arr) s += v; return s; }
        public static int ArraySum(int[,] arr) { int s = 0; foreach (int v in arr) s += v; return s; }
        public static double ArraySum(double[,,] arr) { double s = 0.0; foreach (double v in arr) s += v; return s; }
        public static double ArraySum(double[,,,] arr) { double s = 0.0; foreach (double v in arr) s += v; return s; }
        public static double ArraySum(double[] arr, bool[] mask) { double s = 0.0; for (int i = 0; i < arr.Length; i++) if (mask[i]) s += arr[i]; return s; }
        public static float ArraySum(float[] arr, bool[] mask) { float s = 0.0f; for (int i = 0; i < arr.Length; i++) if (mask[i]) s += arr[i]; return s; }
        public static int ArraySum(int[] arr, bool[] mask) { int s = 0; for (int i = 0; i < arr.Length; i++) if (mask[i]) s += arr[i]; return s; }
        public static double ArraySum(double[,] arr, bool[,] mask) { double s = 0.0; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) if (mask[i, j]) s += arr[i, j]; return s; }
        public static float ArraySum(float[,] arr, bool[,] mask) { float s = 0.0f; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) if (mask[i, j]) s += arr[i, j]; return s; }
        public static int ArraySum(int[,] arr, bool[,] mask) { int s = 0; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) if (mask[i, j]) s += arr[i, j]; return s; }
        public static double ArrayProduct(double[] arr) { double p = 1.0; for (int i = 0; i < arr.Length; i++) p *= arr[i]; return p; }
        public static int ArrayProduct(int[] arr) { int p = 1; for (int i = 0; i < arr.Length; i++) p *= arr[i]; return p; }
        public static double ArrayMax(double[] arr) { double m = double.NegativeInfinity; for (int i = 0; i < arr.Length; i++) if (arr[i] > m) m = arr[i]; return m; }
        public static float ArrayMax(float[] arr) { float m = float.NegativeInfinity; for (int i = 0; i < arr.Length; i++) if (arr[i] > m) m = arr[i]; return m; }
        public static int ArrayMax(int[] arr) { int m = int.MinValue; for (int i = 0; i < arr.Length; i++) if (arr[i] > m) m = arr[i]; return m; }
        public static double ArrayMax(double[,] arr) { double m = double.NegativeInfinity; foreach (double v in arr) if (v > m) m = v; return m; }
        public static float ArrayMax(float[,] arr) { float m = float.NegativeInfinity; foreach (float v in arr) if (v > m) m = v; return m; }
        public static int ArrayMax(int[,] arr) { int m = int.MinValue; foreach (int v in arr) if (v > m) m = v; return m; }
        public static double ArrayMax(double[,,] arr) { double m = double.NegativeInfinity; foreach (double v in arr) if (v > m) m = v; return m; }
        public static float ArrayMax(float[,,] arr) { float m = float.NegativeInfinity; foreach (float v in arr) if (v > m) m = v; return m; }
        public static int ArrayMax(int[,,] arr) { int m = int.MinValue; foreach (int v in arr) if (v > m) m = v; return m; }
        public static double ArrayMax(double[,,,] arr) { double m = double.NegativeInfinity; foreach (double v in arr) if (v > m) m = v; return m; }
        public static float ArrayMax(float[,,,] arr) { float m = float.NegativeInfinity; foreach (float v in arr) if (v > m) m = v; return m; }
        public static int ArrayMax(int[,,,] arr) { int m = int.MinValue; foreach (int v in arr) if (v > m) m = v; return m; }
        public static double ArrayMax(double[] arr, bool[] mask) { double m = double.NegativeInfinity; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] > m) m = arr[i]; return m; }
        public static float ArrayMax(float[] arr, bool[] mask) { float m = float.NegativeInfinity; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] > m) m = arr[i]; return m; }
        public static int ArrayMax(int[] arr, bool[] mask) { int m = int.MinValue; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] > m) m = arr[i]; return m; }
        public static double ArrayMax(double[,] arr, bool[,] mask) { double m = double.NegativeInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) if (mask[i, j] && arr[i, j] > m) m = arr[i, j]; return m; }
        public static float ArrayMax(float[,] arr, bool[,] mask) { float m = float.NegativeInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) if (mask[i, j] && arr[i, j] > m) m = arr[i, j]; return m; }
        public static int ArrayMax(int[,] arr, bool[,] mask) { int m = int.MinValue; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) if (mask[i, j] && arr[i, j] > m) m = arr[i, j]; return m; }
        public static double ArrayMax(double[,,] arr, bool[,,] mask) { double m = double.NegativeInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) if (mask[i, j, k] && arr[i, j, k] > m) m = arr[i, j, k]; return m; }
        public static float ArrayMax(float[,,] arr, bool[,,] mask) { float m = float.NegativeInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) if (mask[i, j, k] && arr[i, j, k] > m) m = arr[i, j, k]; return m; }
        public static double ArrayMaxDim(double[] arr, int dim) { return ArrayMax(arr); }
        public static float ArrayMaxDim(float[] arr, int dim) { return ArrayMax(arr); }
        public static int ArrayMaxDim(int[] arr, int dim) { return ArrayMax(arr); }
        public static double[] ArrayMaxDim(double[,] arr, int dim)
        {
            int r0 = arr.GetLength(0), r1 = arr.GetLength(1);
            if (dim == 1) { var r = new double[r1]; for (int j = 0; j < r1; j++) { double m = double.NegativeInfinity; for (int i = 0; i < r0; i++) if (arr[i, j] > m) m = arr[i, j]; r[j] = m; } return r; }
            else { var r = new double[r0]; for (int i = 0; i < r0; i++) { double m = double.NegativeInfinity; for (int j = 0; j < r1; j++) if (arr[i, j] > m) m = arr[i, j]; r[i] = m; } return r; }
        }
        public static float[] ArrayMaxDim(float[,] arr, int dim)
        {
            int r0 = arr.GetLength(0), r1 = arr.GetLength(1);
            if (dim == 1) { var r = new float[r1]; for (int j = 0; j < r1; j++) { float m = float.NegativeInfinity; for (int i = 0; i < r0; i++) if (arr[i, j] > m) m = arr[i, j]; r[j] = m; } return r; }
            else { var r = new float[r0]; for (int i = 0; i < r0; i++) { float m = float.NegativeInfinity; for (int j = 0; j < r1; j++) if (arr[i, j] > m) m = arr[i, j]; r[i] = m; } return r; }
        }
        public static int[] ArrayMaxDim(int[,] arr, int dim)
        {
            int r0 = arr.GetLength(0), r1 = arr.GetLength(1);
            if (dim == 1) { var r = new int[r1]; for (int j = 0; j < r1; j++) { int m = int.MinValue; for (int i = 0; i < r0; i++) if (arr[i, j] > m) m = arr[i, j]; r[j] = m; } return r; }
            else { var r = new int[r0]; for (int i = 0; i < r0; i++) { int m = int.MinValue; for (int j = 0; j < r1; j++) if (arr[i, j] > m) m = arr[i, j]; r[i] = m; } return r; }
        }
        public static double ArrayMinDim(double[] arr, int dim) { return ArrayMin(arr); }
        public static float ArrayMinDim(float[] arr, int dim) { return ArrayMin(arr); }
        public static int ArrayMinDim(int[] arr, int dim) { return ArrayMin(arr); }
        public static double[] ArrayMinDim(double[,] arr, int dim)
        {
            int r0 = arr.GetLength(0), r1 = arr.GetLength(1);
            if (dim == 1) { var r = new double[r1]; for (int j = 0; j < r1; j++) { double m = double.PositiveInfinity; for (int i = 0; i < r0; i++) if (arr[i, j] < m) m = arr[i, j]; r[j] = m; } return r; }
            else { var r = new double[r0]; for (int i = 0; i < r0; i++) { double m = double.PositiveInfinity; for (int j = 0; j < r1; j++) if (arr[i, j] < m) m = arr[i, j]; r[i] = m; } return r; }
        }
        public static double ArraySumDim(double[] arr, int dim) { return ArraySum(arr); }
        public static float ArraySumDim(float[] arr, int dim) { return ArraySum(arr); }
        public static int ArraySumDim(int[] arr, int dim) { return ArraySum(arr); }
        public static double[] ArraySumDim(double[,] arr, int dim)
        {
            int r0 = arr.GetLength(0), r1 = arr.GetLength(1);
            if (dim == 1) { var r = new double[r1]; for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) r[j] += arr[i, j]; return r; }
            else { var r = new double[r0]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i] += arr[i, j]; return r; }
        }
        public static double ArrayMin(double[] arr) { double m = double.PositiveInfinity; for (int i = 0; i < arr.Length; i++) if (arr[i] < m) m = arr[i]; return m; }
        public static float ArrayMin(float[] arr) { float m = float.PositiveInfinity; for (int i = 0; i < arr.Length; i++) if (arr[i] < m) m = arr[i]; return m; }
        public static int ArrayMin(int[] arr) { int m = int.MaxValue; for (int i = 0; i < arr.Length; i++) if (arr[i] < m) m = arr[i]; return m; }
        public static double ArrayMin(double[,] arr) { double m = double.PositiveInfinity; foreach (double v in arr) if (v < m) m = v; return m; }
        public static float ArrayMin(float[,] arr) { float m = float.PositiveInfinity; foreach (float v in arr) if (v < m) m = v; return m; }
        public static int ArrayMin(int[,] arr) { int m = int.MaxValue; foreach (int v in arr) if (v < m) m = v; return m; }
        public static double ArrayMin(double[,,] arr) { double m = double.PositiveInfinity; foreach (double v in arr) if (v < m) m = v; return m; }
        public static float ArrayMin(float[,,] arr) { float m = float.PositiveInfinity; foreach (float v in arr) if (v < m) m = v; return m; }
        public static int ArrayMin(int[,,] arr) { int m = int.MaxValue; foreach (int v in arr) if (v < m) m = v; return m; }
        public static double ArrayMin(double[,,,] arr) { double m = double.PositiveInfinity; foreach (double v in arr) if (v < m) m = v; return m; }
        public static float ArrayMin(float[,,,] arr) { float m = float.PositiveInfinity; foreach (float v in arr) if (v < m) m = v; return m; }
        public static int ArrayMin(int[,,,] arr) { int m = int.MaxValue; foreach (int v in arr) if (v < m) m = v; return m; }
        public static double ArrayMin(double[] arr, bool[] mask) { double m = double.PositiveInfinity; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] < m) m = arr[i]; return m; }
        public static float ArrayMin(float[] arr, bool[] mask) { float m = float.PositiveInfinity; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] < m) m = arr[i]; return m; }
        public static int ArrayMin(int[] arr, bool[] mask) { int m = int.MaxValue; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] < m) m = arr[i]; return m; }
        public static double ArrayMin(double[,] arr, bool[,] mask) { double m = double.PositiveInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) if (mask[i, j] && arr[i, j] < m) m = arr[i, j]; return m; }
        public static float ArrayMin(float[,] arr, bool[,] mask) { float m = float.PositiveInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) if (mask[i, j] && arr[i, j] < m) m = arr[i, j]; return m; }
        public static int ArrayMin(int[,] arr, bool[,] mask) { int m = int.MaxValue; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) if (mask[i, j] && arr[i, j] < m) m = arr[i, j]; return m; }
        public static double ArrayMin(double[,,] arr, bool[,,] mask) { double m = double.PositiveInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) if (mask[i, j, k] && arr[i, j, k] < m) m = arr[i, j, k]; return m; }
        public static float ArrayMin(float[,,] arr, bool[,,] mask) { float m = float.PositiveInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) if (mask[i, j, k] && arr[i, j, k] < m) m = arr[i, j, k]; return m; }
        public static int[] ArrayMaxLoc(double[,,] arr, bool[,,] mask) { int b0 = -1, b1 = -1, b2 = -1; double m = double.NegativeInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int k = 0; k < r2; k++) for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (mask[i, j, k] && arr[i, j, k] > m) { m = arr[i, j, k]; b0 = i; b1 = j; b2 = k; } return new int[] { b0 + 1, b1 + 1, b2 + 1 }; }
        public static int[] ArrayMaxLoc(float[,,] arr, bool[,,] mask) { int b0 = -1, b1 = -1, b2 = -1; float m = float.NegativeInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int k = 0; k < r2; k++) for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (mask[i, j, k] && arr[i, j, k] > m) { m = arr[i, j, k]; b0 = i; b1 = j; b2 = k; } return new int[] { b0 + 1, b1 + 1, b2 + 1 }; }
        public static int[] ArrayMinLoc(double[,,] arr, bool[,,] mask) { int b0 = -1, b1 = -1, b2 = -1; double m = double.PositiveInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int k = 0; k < r2; k++) for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (mask[i, j, k] && arr[i, j, k] < m) { m = arr[i, j, k]; b0 = i; b1 = j; b2 = k; } return new int[] { b0 + 1, b1 + 1, b2 + 1 }; }
        public static int[] ArrayMinLoc(float[,,] arr, bool[,,] mask) { int b0 = -1, b1 = -1, b2 = -1; float m = float.PositiveInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1), r2 = arr.GetLength(2); for (int k = 0; k < r2; k++) for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (mask[i, j, k] && arr[i, j, k] < m) { m = arr[i, j, k]; b0 = i; b1 = j; b2 = k; } return new int[] { b0 + 1, b1 + 1, b2 + 1 }; }
        public static int[] ArrayMaxLoc(double[] arr) { int best = 0; for (int i = 1; i < arr.Length; i++) if (arr[i] > arr[best]) best = i; return new int[] { best + 1 }; }
        public static int[] ArrayMaxLoc(float[] arr) { int best = 0; for (int i = 1; i < arr.Length; i++) if (arr[i] > arr[best]) best = i; return new int[] { best + 1 }; }
        public static int[] ArrayMaxLoc(int[] arr) { int best = 0; for (int i = 1; i < arr.Length; i++) if (arr[i] > arr[best]) best = i; return new int[] { best + 1 }; }
        public static int[] ArrayMaxLoc(double[,] arr) { int b0 = 0, b1 = 0; double m = double.NegativeInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (arr[i, j] > m) { m = arr[i, j]; b0 = i; b1 = j; } return new int[] { b0 + 1, b1 + 1 }; }
        public static int[] ArrayMaxLoc(float[,] arr) { int b0 = 0, b1 = 0; float m = float.NegativeInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (arr[i, j] > m) { m = arr[i, j]; b0 = i; b1 = j; } return new int[] { b0 + 1, b1 + 1 }; }
        public static int[] ArrayMaxLoc(int[,] arr) { int b0 = 0, b1 = 0; int m = int.MinValue; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (arr[i, j] > m) { m = arr[i, j]; b0 = i; b1 = j; } return new int[] { b0 + 1, b1 + 1 }; }
        public static int[] ArrayMaxLoc(double[] arr, bool[] mask) { int best = -1; double m = double.NegativeInfinity; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] > m) { m = arr[i]; best = i; } return new int[] { best + 1 }; }
        public static int[] ArrayMaxLoc(float[] arr, bool[] mask) { int best = -1; float m = float.NegativeInfinity; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] > m) { m = arr[i]; best = i; } return new int[] { best + 1 }; }
        public static int[] ArrayMinLoc(double[] arr) { int best = 0; for (int i = 1; i < arr.Length; i++) if (arr[i] < arr[best]) best = i; return new int[] { best + 1 }; }
        public static int[] ArrayMinLoc(float[] arr) { int best = 0; for (int i = 1; i < arr.Length; i++) if (arr[i] < arr[best]) best = i; return new int[] { best + 1 }; }
        public static int[] ArrayMinLoc(int[] arr) { int best = 0; for (int i = 1; i < arr.Length; i++) if (arr[i] < arr[best]) best = i; return new int[] { best + 1 }; }
        public static int[] ArrayMinLoc(double[,] arr) { int b0 = 0, b1 = 0; double m = double.PositiveInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (arr[i, j] < m) { m = arr[i, j]; b0 = i; b1 = j; } return new int[] { b0 + 1, b1 + 1 }; }
        public static int[] ArrayMinLoc(float[,] arr) { int b0 = 0, b1 = 0; float m = float.PositiveInfinity; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (arr[i, j] < m) { m = arr[i, j]; b0 = i; b1 = j; } return new int[] { b0 + 1, b1 + 1 }; }
        public static int[] ArrayMinLoc(int[,] arr) { int b0 = 0, b1 = 0; int m = int.MaxValue; int r0 = arr.GetLength(0), r1 = arr.GetLength(1); for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (arr[i, j] < m) { m = arr[i, j]; b0 = i; b1 = j; } return new int[] { b0 + 1, b1 + 1 }; }
        public static int[] ArrayMinLoc(double[] arr, bool[] mask) { int best = -1; double m = double.PositiveInfinity; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] < m) { m = arr[i]; best = i; } return new int[] { best + 1 }; }
        public static int[] ArrayMinLoc(float[] arr, bool[] mask) { int best = -1; float m = float.PositiveInfinity; for (int i = 0; i < arr.Length; i++) if (mask[i] && arr[i] < m) { m = arr[i]; best = i; } return new int[] { best + 1 }; }
        public static int ArrayFindLocDim<T>(T[] arr, T val) { if (arr == null) return 0; var cmp = System.Collections.Generic.EqualityComparer<T>.Default; for (int i = 0; i < arr.Length; i++) if (cmp.Equals(arr[i], val)) return i + 1; return 0; }
        public static int[] ArrayFindLoc<T>(T[] arr, T val) { return new int[] { ArrayFindLocDim(arr, val) }; }
        public static double DotProduct(double[] a, double[] b) { double s = 0.0; int n = Math.Min(a.Length, b.Length); for (int i = 0; i < n; i++) s += a[i] * b[i]; return s; }
        public static float DotProduct(float[] a, float[] b) { float s = 0.0f; int n = Math.Min(a.Length, b.Length); for (int i = 0; i < n; i++) s += a[i] * b[i]; return s; }
        public static int DotProduct(int[] a, int[] b) { int s = 0; int n = Math.Min(a.Length, b.Length); for (int i = 0; i < n; i++) s += a[i] * b[i]; return s; }

        public static double Asinh(double x) { return Math.Log(x + Math.Sqrt(x * x + 1.0)); }
        public static double Acosh(double x) { return Math.Log(x + Math.Sqrt(x * x - 1.0)); }
        public static double Atanh(double x) { return 0.5 * Math.Log((1.0 + x) / (1.0 - x)); }

        public static void ArrayFill<T>(DualRankArray<T> arr, T value) { if (arr != null) arr.Fill(value); }

        public static T[] GetIndexedSlice1D<T>(T[] arr, int[] oneBasedIndices)
        {
            if (arr == null || oneBasedIndices == null) return new T[0];
            T[] res = new T[oneBasedIndices.Length];
            for (int i = 0; i < oneBasedIndices.Length; i++) res[i] = arr[oneBasedIndices[i] - 1];
            return res;
        }
        public static void SetIndexedSlice1D<T>(T[] target, int[] oneBasedIndices, T[] values)
        {
            if (target == null || oneBasedIndices == null || values == null) return;
            int n = Math.Min(oneBasedIndices.Length, values.Length);
            for (int i = 0; i < n; i++) target[oneBasedIndices[i] - 1] = values[i];
        }
        public static void SetIndexedSlice1D<T>(T[] target, int[] oneBasedIndices, T value)
        {
            if (target == null || oneBasedIndices == null) return;
            for (int i = 0; i < oneBasedIndices.Length; i++) target[oneBasedIndices[i] - 1] = value;
        }

        public static T[] ArrayCShift<T>(T[] arr, int shift)
        {
            if (arr == null || arr.Length == 0) return arr;
            int n = arr.Length;
            int s = ((shift % n) + n) % n;
            T[] res = new T[n];
            for (int i = 0; i < n; i++) res[i] = arr[(i + s) % n];
            return res;
        }
        public static T[,] ArrayCShift<T>(T[,] arr, int shift, int dim = 1)
        {
            if (arr == null) return null;
            int r0 = arr.GetLength(0), r1 = arr.GetLength(1);
            T[,] res = new T[r0, r1];
            if (dim == 1 && r0 > 0)
            {
                int s = ((shift % r0) + r0) % r0;
                for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) res[i, j] = arr[(i + s) % r0, j];
            }
            else if (r1 > 0)
            {
                int s = ((shift % r1) + r1) % r1;
                for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) res[i, j] = arr[i, (j + s) % r1];
            }
            return res;
        }
        public static T[] ArrayEOShift<T>(T[] arr, int shift, T boundary = default(T))
        {
            if (arr == null || arr.Length == 0) return arr;
            int n = arr.Length;
            T[] res = new T[n];
            for (int i = 0; i < n; i++)
            {
                int src = i + shift;
                res[i] = (src >= 0 && src < n) ? arr[src] : boundary;
            }
            return res;
        }
        public static T[] ArrayPack<T>(T[] arr, bool[] mask, T[] vector = null)
        {
            if (arr == null) return new T[0];
            var list = new System.Collections.Generic.List<T>();
            int n = Math.Min(arr.Length, mask != null ? mask.Length : arr.Length);
            for (int i = 0; i < n; i++) if (mask == null || mask[i]) list.Add(arr[i]);
            if (vector != null) { for (int i = list.Count; i < vector.Length; i++) list.Add(vector[i]); }
            return list.ToArray();
        }
        public static T[] ArrayPack<T>(T[,] arr, bool[,] mask, T[] vector = null)
        {
            if (arr == null) return new T[0];
            int r0 = arr.GetLength(0), r1 = arr.GetLength(1);
            var list = new System.Collections.Generic.List<T>();
            for (int j = 0; j < r1; j++) for (int i = 0; i < r0; i++) if (mask == null || mask[i, j]) list.Add(arr[i, j]);
            if (vector != null) { for (int i = list.Count; i < vector.Length; i++) list.Add(vector[i]); }
            return list.ToArray();
        }
        public static T FortranTransfer<T>(object source, T mold)
        {
            if (source == null) return default(T);
            if (typeof(T) == typeof(string) && source is string[])
                return (T)(object)string.Concat((string[])source);
            if (source is T) return (T)source;
            if (typeof(T) == typeof(int))
            {
                if (source is float) return (T)(object)BitConverter.ToInt32(BitConverter.GetBytes((float)source), 0);
                if (source is double) return (T)(object)BitConverter.ToInt32(BitConverter.GetBytes((double)source), 0);
                return (T)(object)Convert.ToInt32(source);
            }
            if (typeof(T) == typeof(long))
            {
                if (source is double) return (T)(object)BitConverter.DoubleToInt64Bits((double)source);
                return (T)(object)Convert.ToInt64(source);
            }
            if (typeof(T) == typeof(float) && source is int)
                return (T)(object)BitConverter.ToSingle(BitConverter.GetBytes((int)source), 0);
            if (typeof(T) == typeof(double) && source is long)
                return (T)(object)BitConverter.Int64BitsToDouble((long)source);
            if (typeof(T) == typeof(string) && source is byte[])
                return (T)(object)System.Text.Encoding.ASCII.GetString((byte[])source);
            try { return (T)Convert.ChangeType(source, typeof(T)); } catch { return default(T); }
        }
        public static T[] FortranTransferArray<T>(object source, T[] mold)
        {
            if (source is T[]) return (T[])((T[])source).Clone();
            if (typeof(T) == typeof(string) && source is string)
            {
                string str = (string)source;
                int len = mold != null && mold.Length > 0 ? mold.Length : str.Length;
                T[] res = new T[len];
                for (int i = 0; i < len; i++)
                    res[i] = (T)(object)(i < str.Length ? str[i].ToString() : "" "");
                return res;
            }
            if (typeof(T) == typeof(sbyte) || typeof(T) == typeof(byte))
            {
                byte[] bytes = source is string ? System.Text.Encoding.ASCII.GetBytes((string)source)
                    : (source is int ? BitConverter.GetBytes((int)source)
                    : (source is double ? BitConverter.GetBytes((double)source)
                    : (source is float ? BitConverter.GetBytes((float)source) : new byte[0])));
                T[] res = new T[bytes.Length];
                for (int i = 0; i < bytes.Length; i++) res[i] = typeof(T) == typeof(sbyte) ? (T)(object)unchecked((sbyte)bytes[i]) : (T)(object)bytes[i];
                return res;
            }
            return mold != null ? new T[mold.Length] : new T[0];
        }

        public static void SetSlice4D<T>(T[,,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, int s3, int e3, int st3, Array values)
        {
            T[] flat = SeqTo1D<T>(values);
            SetSlice4D(target, s0, e0, st0, s1, e1, st1, s2, e2, st2, s3, e3, st3, flat);
        }
        
        public static void SetSlice3D<T>(T[,,] target, int s0, int e0, int st0, int s1, int e1, int st1, int s2, int e2, int st2, Array values)
        {
            T[] flat = SeqTo1D<T>(values);
            SetSlice3D(target, s0, e0, st0, s1, e1, st1, s2, e2, st2, flat);
        }
        
        public static bool FortranStringEquals(object a, object b)
        {
            if (a is string && b is string) return FortranStringEquals((string)a, (string)b);
            if (a is int && b is string) return (int)a == FortranCharToInt((string)b);
            if (a is string && b is int) return FortranCharToInt((string)a) == (int)b;
            if (a is float && b is string) return (float)a == FortranCharToFloat((string)b);
            if (a is string && b is float) return FortranCharToFloat((string)a) == (float)b;
            if (a is double && b is string) return (double)a == FortranCharToDouble((string)b);
            if (a is string && b is double) return FortranCharToDouble((string)a) == (double)b;
            string sa = Convert.ToString(a, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            string sb = Convert.ToString(b, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            return FortranStringEquals(sa, sb);
        }
        
        public static float ArraySum(float[,,] arr) { float s = 0.0f; foreach (float v in arr) s += v; return s; }
        public static float ArraySum(float[,,,] arr) { float s = 0.0f; foreach (float v in arr) s += v; return s; }
        public static int ArraySum(int[,,] arr) { int s = 0; foreach (int v in arr) s += v; return s; }
        public static double[] ArrayMap(int[] a, Func<double, double> fn) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = fn(a[i]); return r; }
        public static double[,] ArrayMap(int[,] a, Func<double, double> fn) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = fn(a[i, j]); return r; }
        public static double[,,] ArrayMap(float[,,] a, Func<double, double> fn) { int r0 = a.GetLength(0), r1 = a.GetLength(1), r2 = a.GetLength(2); var r = new double[r0, r1, r2]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) r[i, j, k] = fn(a[i, j, k]); return r; }
        public static double[,,] ArrayMap(double[,,] a, Func<double, double> fn) { int r0 = a.GetLength(0), r1 = a.GetLength(1), r2 = a.GetLength(2); var r = new double[r0, r1, r2]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) r[i, j, k] = fn(a[i, j, k]); return r; }
        public static T[] InitFilledArray<T>(T[] arr, T val) { ArrayFill(arr, val); return arr; }
        public static T[,] InitFilledArray<T>(T[,] arr, T val) { ArrayFill(arr, val); return arr; }
        public static T[,,] InitFilledArray<T>(T[,,] arr, T val) { ArrayFill(arr, val); return arr; }
        public static bool ArrayAny(bool[,] mask) { if (mask == null) return false; foreach (bool b in mask) if (b) return true; return false; }
        public static bool ArrayAll(bool[,] mask) { if (mask == null) return true; foreach (bool b in mask) if (!b) return false; return true; }
        public static int ArrayCount(bool[,] mask) { if (mask == null) return 0; int c = 0; foreach (bool b in mask) if (b) c++; return c; }

        // Scalar-left comparisons & int/2D elementwise helpers
        public static bool[] ArrayEqMask(double a, double[] b) { return ArrayEqMask(b, a); }
        public static bool[] ArrayEqMask(int a, int[] b) { return ArrayEqMask(b, a); }
        public static bool[] ArrayNeMask(double a, double[] b) { return ArrayNeMask(b, a); }
        public static bool[] ArrayNeMask(int a, int[] b) { return ArrayNeMask(b, a); }
        public static bool[] ArrayLtMask(double a, double[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a < b[i]; return r; }
        public static bool[] ArrayLtMask(int a, int[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a < b[i]; return r; }
        public static bool[] ArrayLeMask(double a, double[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a <= b[i]; return r; }
        public static bool[] ArrayLeMask(int a, int[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a <= b[i]; return r; }
        public static bool[] ArrayGtMask(double a, double[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a > b[i]; return r; }
        public static bool[] ArrayGtMask(int a, int[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a > b[i]; return r; }
        public static bool[] ArrayGeMask(double a, double[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a >= b[i]; return r; }
        public static bool[] ArrayGeMask(int a, int[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a >= b[i]; return r; }

        public static int[] ArrayAdd(int[] a, int[] b) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b[i]; return r; }
        public static int[] ArrayAdd(int[] a, int b) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b; return r; }
        public static int[] ArrayAdd(int a, int[] b) { var r = new int[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a + b[i]; return r; }
        public static double[] ArrayAdd(double[] a, int[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b[i]; return r; }
        public static double[] ArrayAdd(int[] a, double[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b[i]; return r; }
        public static double[] ArrayAdd(int[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b; return r; }
        public static double[] ArrayAdd(double a, int[] b) { var r = new double[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a + b[i]; return r; }

        public static int[] ArraySub(int[] a, int[] b) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b[i]; return r; }
        public static int[] ArraySub(int[] a, int b) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b; return r; }
        public static int[] ArraySub(int a, int[] b) { var r = new int[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a - b[i]; return r; }
        public static double[] ArraySub(int[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b; return r; }
        public static double[] ArraySub(double a, int[] b) { var r = new double[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a - b[i]; return r; }

        public static int[] ArrayMul(int[] a, int[] b) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b[i]; return r; }
        public static int[] ArrayMul(int[] a, int b) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b; return r; }
        public static int[] ArrayMul(int a, int[] b) { var r = new int[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a * b[i]; return r; }
        public static double[] ArrayMul(int[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b; return r; }
        public static double[] ArrayMul(double a, int[] b) { var r = new double[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a * b[i]; return r; }

        public static int[] ArrayDiv(int[] a, int[] b) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b[i]; return r; }
        public static int[] ArrayDiv(int[] a, int b) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b; return r; }
        public static int[] ArrayDiv(int a, int[] b) { var r = new int[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a / b[i]; return r; }
        public static double[] ArrayDiv(int[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b; return r; }
        public static double[] ArrayDiv(double a, int[] b) { var r = new double[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a / b[i]; return r; }

        public static double[,] ArrayAdd(double[,] a, double[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] + b[i, j]; return r; }
        public static double[,] ArrayAdd(double[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] + b; return r; }
        public static double[,] ArrayAdd(double a, double[,] b) { return ArrayAdd(b, a); }
        public static double[,] ArraySub(double[,] a, double[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] - b[i, j]; return r; }
        public static double[,] ArraySub(double[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] - b; return r; }
        public static double[,] ArraySub(double a, double[,] b) { int r0 = b.GetLength(0), r1 = b.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a - b[i, j]; return r; }
        public static double[,] ArrayMul(double[,] a, double[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] * b[i, j]; return r; }
        public static double[,] ArrayMul(double[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] * b; return r; }
        public static double[,] ArrayMul(double a, double[,] b) { return ArrayMul(b, a); }
        public static double[,] ArrayDiv(double[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] / b; return r; }
        public static double[,] ArrayDiv(double a, double[,] b) { int r0 = b.GetLength(0), r1 = b.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a / b[i, j]; return r; }
        
        // Float 1D/2D/3D & mixed float/double elementwise arithmetic
        public static float[] ArrayAdd(float[] a, float[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b[i]; return r; }
        public static float[] ArrayAdd(float a, float[] b) { return ArrayAdd(b, a); }
        public static double[] ArrayAdd(float[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b; return r; }
        public static double[] ArrayAdd(double a, float[] b) { return ArrayAdd(b, a); }
        public static double[] ArrayAdd(float[] a, double[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b[i]; return r; }
        public static double[] ArrayAdd(double[] a, float[] b) { return ArrayAdd(b, a); }
        public static float[] ArrayAdd(float[] a, int[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] + b[i]; return r; }
        public static float[] ArrayAdd(int[] a, float[] b) { return ArrayAdd(b, a); }
        public static float[] ArraySub(float[] a, float[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b[i]; return r; }
        public static float[] ArraySub(float[] a, float b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b; return r; }
        public static float[] ArraySub(float a, float[] b) { var r = new float[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a - b[i]; return r; }
        public static double[] ArraySub(float[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b; return r; }
        public static double[] ArraySub(double a, float[] b) { var r = new double[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a - b[i]; return r; }
        public static double[] ArraySub(float[] a, double[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b[i]; return r; }
        public static double[] ArraySub(double[] a, float[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] - b[i]; return r; }
        public static float[] ArrayMul(float[] a, float[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b[i]; return r; }
        public static float[] ArrayMul(float[] a, float b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b; return r; }
        public static float[] ArrayMul(float a, float[] b) { return ArrayMul(b, a); }
        public static float[] ArrayMul(double a, float[] b) { return ArrayMul(b, a); }
        public static double[] ArrayMul(float[] a, double[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] * b[i]; return r; }
        public static double[] ArrayMul(double[] a, float[] b) { return ArrayMul(b, a); }
        public static float[] ArrayDiv(float[] a, float[] b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b[i]; return r; }
        public static float[] ArrayDiv(float[] a, float b) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b; return r; }
        public static float[] ArrayDiv(float a, float[] b) { var r = new float[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a / b[i]; return r; }
        public static double[] ArrayDiv(float[] a, double b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b; return r; }
        public static double[] ArrayDiv(double a, float[] b) { var r = new double[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a / b[i]; return r; }
        public static double[] ArrayDiv(float[] a, double[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b[i]; return r; }
        public static double[] ArrayDiv(double[] a, float[] b) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] / b[i]; return r; }
        
        // 2D & 3D float/int arithmetic
        public static float[,] ArrayAdd(float[,] a, float[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] + b[i, j]; return r; }
        public static float[,] ArrayAdd(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = (float)(a[i, j] + b); return r; }
        public static float[,] ArrayAdd(double a, float[,] b) { return ArrayAdd(b, a); }
        public static float[,] ArraySub(float[,] a, float[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] - b[i, j]; return r; }
        public static float[,] ArraySub(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = (float)(a[i, j] - b); return r; }
        public static float[,] ArraySub(double a, float[,] b) { int r0 = b.GetLength(0), r1 = b.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = (float)(a - b[i, j]); return r; }
        public static float[,] ArrayMul(float[,] a, float[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] * b[i, j]; return r; }
        public static float[,] ArrayMul(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = (float)(a[i, j] * b); return r; }
        public static float[,] ArrayMul(double a, float[,] b) { return ArrayMul(b, a); }
        public static float[,] ArrayDiv(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = (float)(a[i, j] / b); return r; }
        public static float[,] ArrayDiv(double a, float[,] b) { int r0 = b.GetLength(0), r1 = b.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = (float)(a / b[i, j]); return r; }
        public static int[,] ArrayAdd(int[,] a, int b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new int[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] + b; return r; }
        public static int[,] ArraySub(int[,] a, int b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new int[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] - b; return r; }
        
        // Neg, Abs, Map, Pow, MatMul, CopyOrAssign for float / 2D / 3D
        public static float[] ArrayNeg(float[] a) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = -a[i]; return r; }
        public static int[] ArrayNeg(int[] a) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = -a[i]; return r; }
        public static double[,] ArrayNeg(double[,] a) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = -a[i, j]; return r; }
        public static float[,] ArrayNeg(float[,] a) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = -a[i, j]; return r; }
        public static float[,,] ArrayNeg(float[,,] a) { int r0 = a.GetLength(0), r1 = a.GetLength(1), r2 = a.GetLength(2); var r = new float[r0, r1, r2]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) r[i, j, k] = -a[i, j, k]; return r; }
        public static float[] ArrayAbs(float[] a) { var r = new float[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = Math.Abs(a[i]); return r; }
        public static int[] ArrayAbs(int[] a) { var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = Math.Abs(a[i]); return r; }
        public static int[,] ArrayAbs(int[,] a) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new int[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = Math.Abs(a[i, j]); return r; }
        public static float[,,] ArrayAbs(float[,,] a) { int r0 = a.GetLength(0), r1 = a.GetLength(1), r2 = a.GetLength(2); var r = new float[r0, r1, r2]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) for (int k = 0; k < r2; k++) r[i, j, k] = Math.Abs(a[i, j, k]); return r; }
        public static double[] ArrayMap(float[] a, Func<double, double> fn) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = fn(a[i]); return r; }
        public static double[,] ArrayMap(float[,] a, Func<double, double> fn) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = fn(a[i, j]); return r; }
        public static double[,] ArrayMap(double[,] a, Func<double, double> fn) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = fn(a[i, j]); return r; }
        public static double[] ArrayPow(float[] a, double p) { var r = new double[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = Math.Pow(a[i], p); return r; }
        public static float[,] MatMul(float[,] a, float[,] b) { int m = a.GetLength(0), k = a.GetLength(1), n = b.GetLength(1); var res = new float[m, n]; for (int i = 0; i < m; i++) for (int p = 0; p < k; p++) for (int j = 0; j < n; j++) res[i, j] += a[i, p] * b[p, j]; return res; }
        public static float[] CopyOrAssign(float[] target, double[] source) { if (source == null) return null; float[] r = (target != null && target.Length == source.Length) ? target : new float[source.Length]; for (int i = 0; i < source.Length; i++) r[i] = (float)source[i]; return r; }
        public static float[,] CopyOrAssign(float[,] target, double[,] source) { if (source == null) return null; int r0 = source.GetLength(0), r1 = source.GetLength(1); var r = (target != null && target.GetLength(0) == r0 && target.GetLength(1) == r1) ? target : new float[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = (float)source[i, j]; return r; }
        public static double[,] CopyOrAssign(double[,] target, float[,] source) { if (source == null) return null; int r0 = source.GetLength(0), r1 = source.GetLength(1); var r = (target != null && target.GetLength(0) == r0 && target.GetLength(1) == r1) ? target : new double[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = source[i, j]; return r; }
        public static void SetSlice1D(float[] target, int start0, int end0, double value, int step = 1) { SetSlice1D(target, start0, end0, (float)value, step); }
        public static void SetSlice1D(float[] target, int start0, int end0, double[] values, int step = 1) { int count = GetSliceCount(start0, end0, step); for (int i = 0, idx = start0; i < count; i++, idx += step) target[idx] = (float)values[i]; }
        public static void SetSlice1D(double[] target, int start0, int end0, float[] values, int step = 1) { int count = GetSliceCount(start0, end0, step); for (int i = 0, idx = start0; i < count; i++, idx += step) target[idx] = values[i]; }
        public static void SetSlice2D(float[,] target, int r0, int r1, int c0, int c1, double value, int rs = 1, int cs = 1) { SetSlice2D(target, r0, r1, c0, c1, (float)value, rs, cs); }
        public static void SetSlice2D(double[,] target, int r0, int r1, int c0, int c1, float[,] values, int rs = 1, int cs = 1) { int rows = GetSliceCount(r0, r1, rs), cols = GetSliceCount(c0, c1, cs); for (int i = 0, r = r0; i < rows; i++, r += rs) for (int j = 0, c = c0; j < cols; j++, c += cs) target[r, c] = values[i, j]; }
        public static void SetSlice2D(float[,] target, int r0, int r1, int c0, int c1, double[,] values, int rs = 1, int cs = 1) { int rows = GetSliceCount(r0, r1, rs), cols = GetSliceCount(c0, c1, cs); for (int i = 0, r = r0; i < rows; i++, r += rs) for (int j = 0, c = c0; j < cols; j++, c += cs) target[r, c] = (float)values[i, j]; }
        public static void SetSliceRow(float[,] target, int row0, int c0, int c1, double value, int cs = 1) { SetSliceRow(target, row0, c0, c1, (float)value, cs); }
        public static void SetSliceCol(float[,] target, int r0, int r1, int col0, double value, int rs = 1) { SetSliceCol(target, r0, r1, col0, (float)value, rs); }
        
        // Float & 2D relational masks + boolean 2D ops
        public static bool[] ArrayEqMask(float[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] == b; return r; }
        public static bool[] ArrayEqMask(double a, float[] b) { return ArrayEqMask(b, a); }
        public static bool[,] ArrayEqMask<T>(T[,] a, T b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; var cmp = System.Collections.Generic.EqualityComparer<T>.Default; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = cmp.Equals(a[i, j], b); return r; }
        public static bool[,] ArrayEqMask(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] == b; return r; }
        public static bool[,] ArrayEqMask(double a, float[,] b) { return ArrayEqMask(b, a); }
        public static bool[] ArrayNeMask(float[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] != b; return r; }
        public static bool[] ArrayNeMask(double a, float[] b) { return ArrayNeMask(b, a); }
        public static bool[,] ArrayNeMask(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] != b; return r; }
        public static bool[,] ArrayNeMask(double a, float[,] b) { return ArrayNeMask(b, a); }
        public static bool[] ArrayLtMask(float[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] < b; return r; }
        public static bool[] ArrayLtMask(double a, float[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a < b[i]; return r; }
        public static bool[] ArrayLtMask(float[] a, float[] b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] < b[i]; return r; }
        public static bool[,] ArrayLtMask(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] < b; return r; }
        public static bool[,] ArrayLtMask(float[,] a, float[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] < b[i, j]; return r; }
        public static bool[] ArrayLeMask(float[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] <= b; return r; }
        public static bool[] ArrayLeMask(double a, float[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a <= b[i]; return r; }
        public static bool[] ArrayLeMask(float[] a, float[] b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] <= b[i]; return r; }
        public static bool[,] ArrayLeMask(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] <= b; return r; }
        public static bool[,] ArrayLeMask(float[,] a, float[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] <= b[i, j]; return r; }
        public static bool[] ArrayGtMask(float[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] > b; return r; }
        public static bool[] ArrayGtMask(double a, float[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a > b[i]; return r; }
        public static bool[] ArrayGtMask(float[] a, float[] b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] > b[i]; return r; }
        public static bool[,] ArrayGtMask(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] > b; return r; }
        public static bool[,] ArrayGtMask(float[,] a, float[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] > b[i, j]; return r; }
        public static bool[] ArrayGeMask(float[] a, double b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] >= b; return r; }
        public static bool[] ArrayGeMask(double a, float[] b) { var r = new bool[b.Length]; for (int i = 0; i < b.Length; i++) r[i] = a >= b[i]; return r; }
        public static bool[] ArrayGeMask(float[] a, float[] b) { var r = new bool[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i] >= b[i]; return r; }
        public static bool[,] ArrayGeMask(float[,] a, double b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] >= b; return r; }
        public static bool[,] ArrayGeMask(float[,] a, float[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] >= b[i, j]; return r; }
        public static bool[,] ArrayAnd(bool[,] a, bool[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] && b[i, j]; return r; }
        public static bool[,] ArrayOr(bool[,] a, bool[,] b) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = a[i, j] || b[i, j]; return r; }
        public static bool[,] ArrayNot(bool[,] a) { int r0 = a.GetLength(0), r1 = a.GetLength(1); var r = new bool[r0, r1]; for (int i = 0; i < r0; i++) for (int j = 0; j < r1; j++) r[i, j] = !a[i, j]; return r; }
        
        // MAXLOC/MINLOC with DIM=1 (returns scalar 1-based index) & IANY
        public static int ArrayMaxLocDim(double[] arr) { return ArrayMaxLoc(arr)[0]; }
        public static int ArrayMaxLocDim(float[] arr) { return ArrayMaxLoc(arr)[0]; }
        public static int ArrayMaxLocDim(int[] arr) { return ArrayMaxLoc(arr)[0]; }
        public static int ArrayMaxLocDim(double[] arr, bool[] mask) { return ArrayMaxLoc(arr, mask)[0]; }
        public static int ArrayMaxLocDim(float[] arr, bool[] mask) { return ArrayMaxLoc(arr, mask)[0]; }
        public static int ArrayMinLocDim(double[] arr) { return ArrayMinLoc(arr)[0]; }
        public static int ArrayMinLocDim(float[] arr) { return ArrayMinLoc(arr)[0]; }
        public static int ArrayMinLocDim(int[] arr) { return ArrayMinLoc(arr)[0]; }
        public static int ArrayMinLocDim(double[] arr, bool[] mask) { return ArrayMinLoc(arr, mask)[0]; }
        public static int ArrayMinLocDim(float[] arr, bool[] mask) { return ArrayMinLoc(arr, mask)[0]; }
        public static int FortranIAny(int[] arr) { int r = 0; if (arr != null) for (int i = 0; i < arr.Length; i++) r |= arr[i]; return r; }
        public static int FortranIAny(int[,] arr) { int r = 0; if (arr != null) foreach (int v in arr) r |= v; return r; }
    }
";

        public const string FileIoClassCode = @"    public static class FortranFileIO
    {
        private sealed class UnitStream : IDisposable
        {
            public string FilePath;
            public bool Append;
            public bool IsScratch;
            public bool IsUnformatted;
            public bool IsDirect;
            public int RecordLength;
            public StreamReader Reader;
            public StreamWriter Writer;
            public BinaryReader BinReader;
            public BinaryWriter BinWriter;
            public FileStream DirectStream;

            public StreamReader EnsureReader()
            {
                if (Writer != null) { Writer.Flush(); Writer.Dispose(); Writer = null; }
                if (Reader == null) Reader = new StreamReader(FilePath);
                return Reader;
            }

            public StreamWriter EnsureWriter()
            {
                if (Reader != null) { Reader.Dispose(); Reader = null; }
                if (Writer == null) { Writer = new StreamWriter(FilePath, Append); Writer.AutoFlush = true; }
                return Writer;
            }

            public BinaryReader EnsureBinaryReader()
            {
                if (BinWriter != null) { BinWriter.Flush(); BinWriter.Dispose(); BinWriter = null; }
                if (BinReader == null) BinReader = new BinaryReader(File.Open(FilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite));
                return BinReader;
            }

            public BinaryWriter EnsureBinaryWriter()
            {
                if (BinReader != null) { BinReader.Dispose(); BinReader = null; }
                if (BinWriter == null)
                {
                    FileMode mode = IsDirect ? FileMode.OpenOrCreate : (Append ? FileMode.Append : FileMode.Create);
                    BinWriter = new BinaryWriter(File.Open(FilePath, mode, FileAccess.ReadWrite, FileShare.ReadWrite));
                }
                return BinWriter;
            }

            public void Rewind()
            {
                if (Writer != null) { Writer.Flush(); Writer.Dispose(); Writer = null; }
                if (BinWriter != null) { BinWriter.Flush(); BinWriter.Dispose(); BinWriter = null; }
                if (Reader != null) { Reader.BaseStream.Position = 0; Reader.DiscardBufferedData(); }
                if (BinReader != null) { BinReader.BaseStream.Position = 0; }
                if (DirectStream != null) { DirectStream.Position = 0; }
            }

            public void Flush()
            {
                if (Writer != null) Writer.Flush();
                if (BinWriter != null) BinWriter.Flush();
                if (DirectStream != null) DirectStream.Flush();
            }

            public void Dispose()
            {
                if (Reader != null) { Reader.Dispose(); Reader = null; }
                if (Writer != null) { Writer.Flush(); Writer.Dispose(); Writer = null; }
                if (BinReader != null) { BinReader.Dispose(); BinReader = null; }
                if (BinWriter != null) { BinWriter.Flush(); BinWriter.Dispose(); BinWriter = null; }
                if (DirectStream != null) { DirectStream.Dispose(); DirectStream = null; }
                if (IsScratch && !string.IsNullOrEmpty(FilePath) && File.Exists(FilePath))
                {
                    try { File.Delete(FilePath); } catch { }
                }
            }
        }

        private static readonly Dictionary<int, UnitStream> _units = new Dictionary<int, UnitStream>();

        public static void OpenUnit(int unit, string file, string status = ""UNKNOWN"", string action = ""READWRITE"", string position = ""ASIS"", string form = ""FORMATTED"", string access = ""SEQUENTIAL"", int recl = 0)
        {
            int ios;
            OpenUnit(unit, file, status, action, position, form, out ios, access, recl);
            if (ios != 0) throw new IOException(""Failed to open Fortran unit "" + unit + "" for file: "" + file);
        }

        public static void OpenUnit(int unit, string file, string status, string action, string position, string form, out int iostat, string access = ""SEQUENTIAL"", int recl = 0)
        {
            iostat = 0;
            try
            {
                CloseUnit(unit);
                string st = (status ?? ""UNKNOWN"").Trim().ToUpperInvariant();
                string act = (action ?? ""READWRITE"").Trim().ToUpperInvariant();
                string pos = (position ?? ""ASIS"").Trim().ToUpperInvariant();
                string fm = (form ?? ""FORMATTED"").Trim().ToUpperInvariant();
                string acc = (access ?? ""SEQUENTIAL"").Trim().ToUpperInvariant();
                bool isScratch = st == ""SCRATCH"";
                bool isUnformatted = fm == ""UNFORMATTED"";
                bool isDirect = acc == ""DIRECT"";
                string path = isScratch ? Path.GetTempFileName() : (file ?? string.Empty).Trim();

                if (st == ""OLD"" && !File.Exists(path)) throw new FileNotFoundException(""File not found."", path);
                if (st == ""NEW"" && File.Exists(path)) throw new IOException(""File already exists: "" + path);

                var us = new UnitStream
                {
                    FilePath = path,
                    Append = pos == ""APPEND"" && st != ""REPLACE"",
                    IsScratch = isScratch,
                    IsUnformatted = isUnformatted,
                    IsDirect = isDirect,
                    RecordLength = recl
                };

                if (isDirect)
                {
                    us.DirectStream = File.Open(path, st == ""REPLACE"" ? FileMode.Create : FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
                }
                else if (isUnformatted)
                {
                    if (act == ""READ"" || st == ""OLD"") us.EnsureBinaryReader();
                    else if (act == ""WRITE"" || st == ""REPLACE"" || st == ""NEW"") us.EnsureBinaryWriter();
                }
                else
                {
                    if (act == ""READ"" || st == ""OLD"") us.Reader = new StreamReader(path);
                    else if (act == ""WRITE"" || st == ""REPLACE"" || st == ""NEW"")
                    {
                        us.Writer = new StreamWriter(path, us.Append);
                        us.Writer.AutoFlush = true;
                    }
                }
                _units[unit] = us;
            }
            catch { iostat = 1; }
        }

        public static void CloseUnit(int unit) { int ignored; CloseUnit(unit, out ignored); }

        public static void CloseUnit(int unit, out int iostat)
        {
            iostat = 0;
            UnitStream us;
            if (_units.TryGetValue(unit, out us))
            {
                try { us.Dispose(); } catch { iostat = 1; }
                _units.Remove(unit);
            }
        }

                public static void WriteFormattedToUnit(string[] internalLines, string format, params object[] values)
        {
            int ignored;
            WriteFormattedToUnit(internalLines, format, out ignored, values);
        }

        public static void WriteFormattedToUnit(string[] internalLines, string format, out int iostat, params object[] values)
        {
            iostat = 0;
            if (internalLines == null || internalLines.Length == 0) return;
            object[] flat = values ?? new object[0];
            for (int i = 0; i < internalLines.Length; i++)
            {
                int fixedLen = internalLines[i] != null ? internalLines[i].Length : -1;
                string formatted = i < flat.Length
                    ? FormatFortranRecord(format, new object[] { flat[i] })
                    : string.Empty;
                internalLines[i] = fixedLen > 0
                    ? FortranRuntime.AssignFixedString(formatted, fixedLen)
                    : formatted;
            }
        }

        public static void RewindUnit(int unit) { UnitStream us; if (_units.TryGetValue(unit, out us)) us.Rewind(); }
        public static void FlushUnit(int unit) { UnitStream us; if (_units.TryGetValue(unit, out us)) us.Flush(); }
        public static void BackspaceUnit(int unit) { }
        public static void EndfileUnit(int unit) { FlushUnit(unit); }

        public static void WriteUnformattedRecord(int unit, params object[] values)
        {
            int ignored;
            WriteUnformattedRecord(unit, out ignored, values);
        }

        public static void WriteUnformattedRecord(int unit, out int iostat, params object[] values)
        {
            iostat = 0;
            UnitStream us;
            if (!_units.TryGetValue(unit, out us)) { iostat = 1; return; }
            try
            {
                using (var ms = new MemoryStream())
                using (var payload = new BinaryWriter(ms, Encoding.ASCII, true))
                {
                    if (values != null) foreach (object v in values) WriteBinaryValue(payload, v);
                    payload.Flush();
                    byte[] bytes = ms.ToArray();
                    BinaryWriter bw = us.EnsureBinaryWriter();
                    bw.Write(bytes.Length);
                    bw.Write(bytes);
                    bw.Write(bytes.Length);
                    bw.Flush();
                }
            }
            catch { iostat = 1; }
        }

        private static void WriteBinaryValue(BinaryWriter bw, object v)
        {
            if (v is int) bw.Write((int)v);
            else if (v is float) bw.Write((float)v);
            else if (v is double) bw.Write((double)v);
            else if (v is bool) bw.Write((bool)v ? -1 : 0);
            else if (v is string) bw.Write(Encoding.ASCII.GetBytes((string)v));
            else if (v is Array) foreach (object elem in (Array)v) WriteBinaryValue(bw, elem);
        }

        public static byte[] ReadUnformattedRecordBytes(int unit, out int iostat)
        {
            iostat = 0;
            UnitStream us;
            if (!_units.TryGetValue(unit, out us)) { iostat = 1; return new byte[0]; }
            try
            {
                BinaryReader br = us.EnsureBinaryReader();
                if (br.BaseStream.Position >= br.BaseStream.Length) { iostat = -1; return new byte[0]; }
                int len = br.ReadInt32();
                byte[] data = br.ReadBytes(len);
                int trailer = br.ReadInt32();
                if (trailer != len) iostat = 1;
                return data;
            }
            catch (EndOfStreamException) { iostat = -1; return new byte[0]; }
            catch { iostat = 1; return new byte[0]; }
        }

        public static string ReadLineFromUnit(int unit, out int iostat)
        {
            iostat = 0;
            if (unit == 5) { string cl = Console.ReadLine(); if (cl == null) { iostat = -1; return string.Empty; } return cl; }
            UnitStream us;
            if (!_units.TryGetValue(unit, out us)) { iostat = 1; return string.Empty; }
            try
            {
                string line = us.EnsureReader().ReadLine();
                if (line == null) { iostat = -1; return string.Empty; }
                return line;
            }
            catch { iostat = 1; return string.Empty; }
        }

        public static string[] ReadTokensFromUnit(int unit, int minTokens, out int iostat)
        {
            iostat = 0;
            if (unit == 5)
            {
                string cl = Console.ReadLine();
                if (cl == null) { iostat = -1; return new string[0]; }
                return SplitRecordTokens(cl);
            }
            UnitStream us;
            if (!_units.TryGetValue(unit, out us)) { iostat = 1; return new string[0]; }
            try
            {
                StreamReader reader = us.EnsureReader();
                var collected = new List<string>();
                do
                {
                    string line = reader.ReadLine();
                    if (line == null) { if (collected.Count == 0) iostat = -1; break; }
                    collected.AddRange(SplitRecordTokens(line));
                }
                while (collected.Count < minTokens);
                return collected.ToArray();
            }
            catch { iostat = 1; return new string[0]; }
        }

        public static string[] SplitRecordTokens(string line)
        {
            var tokens = new List<string>();
            if (string.IsNullOrEmpty(line)) return tokens.ToArray();
            var current = new StringBuilder();
            char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote != '\0')
                {
                    if (c == quote) { tokens.Add(current.ToString()); current.Clear(); quote = '\0'; }
                    else current.Append(c);
                }
                else if (c == '\'' || c == '""')
                {
                    if (current.Length > 0) { tokens.Add(current.ToString()); current.Clear(); }
                    quote = c;
                }
                else if (char.IsWhiteSpace(c) || c == ',')
                {
                    if (current.Length > 0) { tokens.Add(current.ToString()); current.Clear(); }
                }
                else current.Append(c);
            }
            if (current.Length > 0) tokens.Add(current.ToString());
            return tokens.ToArray();
        }

        public static int ParseInt(string[] tokens, int index)
        {
            if (tokens == null || index >= tokens.Length) return 0;
            int val;
            return int.TryParse(tokens[index].Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out val) ? val : 0;
        }

        public static float ParseFloat(string[] tokens, int index)
        {
            return (float)ParseDouble(tokens, index);
        }

        public static double ParseDouble(string[] tokens, int index)
        {
            if (tokens == null || index >= tokens.Length) return 0.0;
            string norm = Regex.Replace(tokens[index].Trim(), @""(\d(?:\.\d*)?)[Dd]([+-]?\d+)"", ""$1E$2"");
            double val;
            return double.TryParse(norm, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out val) ? val : 0.0;
        }

        public static bool ParseBool(string[] tokens, int index)
        {
            if (tokens == null || index >= tokens.Length) return false;
            string v = tokens[index].Trim().Trim('.').ToUpperInvariant();
            return v == ""T"" || v == ""TRUE"" || v == ""1"";
        }

        public static string ParseString(string[] tokens, int index)
        {
            return (tokens == null || index >= tokens.Length) ? string.Empty : tokens[index];
        }

        public static void WriteLineToUnit(int unit, params object[] values) { int ignored; WriteLineToUnit(unit, out ignored, values); }

        public static void WriteLineToUnit(int unit, out int iostat, params object[] values)
        {
            iostat = 0;
            if (unit == 6) { Console.WriteLine(FormatListDirected(values)); return; }
            if (unit == 0) { Console.Error.WriteLine(FormatListDirected(values)); return; }
            UnitStream us;
            if (!_units.TryGetValue(unit, out us)) { iostat = 1; return; }
            try
            {
                StreamWriter w = us.EnsureWriter();
                if (values == null || values.Length == 0) w.WriteLine();
                else w.WriteLine(FormatListDirected(values));
            }
            catch { iostat = 1; }
        }

        public static void WriteFormattedToUnit(int unit, string formatSpec, params object[] values)
        {
            int ignored;
            WriteFormattedToUnit(unit, formatSpec, out ignored, values);
        }

        public static void WriteFormattedToUnit(int unit, string formatSpec, out int iostat, params object[] values)
        {
            iostat = 0;
            if (unit == 6) { Console.WriteLine(FormatFortranRecord(formatSpec, values)); return; }
            if (unit == 0) { Console.Error.WriteLine(FormatFortranRecord(formatSpec, values)); return; }
            UnitStream us;
            if (!_units.TryGetValue(unit, out us)) { iostat = 1; return; }
            try { us.EnsureWriter().WriteLine(FormatFortranRecord(formatSpec, values)); }
            catch { iostat = 1; }
        }

        public static void WriteFormattedInlineToUnit(int unit, string formatSpec, params object[] values)
        {
            if (unit == 6) { Console.Write(FormatFortranRecord(formatSpec, values)); return; }
            if (unit == 0) { Console.Error.Write(FormatFortranRecord(formatSpec, values)); return; }
            UnitStream us;
            if (_units.TryGetValue(unit, out us)) { try { us.EnsureWriter().Write(FormatFortranRecord(formatSpec, values)); } catch { } }
        }

        public static void WriteFormattedInlineToUnit(int unit, string formatSpec, out int iostat, params object[] values)
        {
            iostat = 0;
            if (unit == 6) { Console.Write(FormatFortranRecord(formatSpec, values)); return; }
            if (unit == 0) { Console.Error.Write(FormatFortranRecord(formatSpec, values)); return; }
            UnitStream us;
            if (!_units.TryGetValue(unit, out us)) { iostat = 1; return; }
            try { us.EnsureWriter().Write(FormatFortranRecord(formatSpec, values)); }
            catch { iostat = 1; }
        }

        public static string FormatListDirected(params object[] values)
        {
            if (values == null || values.Length == 0) return string.Empty;
            var parts = new string[values.Length];
            for (int i = 0; i < values.Length; i++) parts[i] = Convert.ToString(values[i], System.Globalization.CultureInfo.InvariantCulture);
            return string.Join("" "", parts);
        }

        public static string FormatFortranRecord(string formatSpec, params object[] values)
        {
            if (string.IsNullOrWhiteSpace(formatSpec) || formatSpec.Trim() == ""*"") return FormatListDirected(values);
            string inner = formatSpec.Trim();
            if (inner.StartsWith(""("") && inner.EndsWith("")"")) inner = inner.Substring(1, inner.Length - 2);
            var sb = new StringBuilder();
            int valIdx = 0;
            FormatGroup(inner, values, ref valIdx, sb);
            while (values != null && valIdx < values.Length)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(Convert.ToString(values[valIdx++], System.Globalization.CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static void FormatGroup(string inner, object[] values, ref int valIdx, StringBuilder sb)
        {
            foreach (string rawDesc in SplitFormatTokens(inner))
            {
                string d = rawDesc.Trim();
                if (string.IsNullOrEmpty(d)) continue;
                if ((d.StartsWith(""'"") && d.EndsWith(""'"")) || (d.StartsWith(""\"""") && d.EndsWith(""\"""")))
                {
                    sb.Append(d.Substring(1, d.Length - 2));
                    continue;
                }
                if (d == ""/"") { sb.AppendLine(); continue; }
                Match grpMatch = Regex.Match(d, @""^(\d*)\((.+)\)$"");
                if (grpMatch.Success)
                {
                    int rep = string.IsNullOrEmpty(grpMatch.Groups[1].Value) ? 1 : int.Parse(grpMatch.Groups[1].Value);
                    for (int r = 0; r < rep && (values == null || valIdx < values.Length); r++)
                        FormatGroup(grpMatch.Groups[2].Value, values, ref valIdx, sb);
                    continue;
                }
                Match xMatch = Regex.Match(d, @""^(\d*)X$"", RegexOptions.IgnoreCase);
                if (xMatch.Success)
                {
                    sb.Append(new string(' ', string.IsNullOrEmpty(xMatch.Groups[1].Value) ? 1 : int.Parse(xMatch.Groups[1].Value)));
                    continue;
                }
                Match m = Regex.Match(d, @""^(\d*)(ES|EN|E|D|F|G|I|A|L)(\d*)(?:\.(\d+))?$"", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                int repeat = string.IsNullOrEmpty(m.Groups[1].Value) ? 1 : int.Parse(m.Groups[1].Value);
                string code = m.Groups[2].Value.ToUpperInvariant();
                int width = string.IsNullOrEmpty(m.Groups[3].Value) ? 0 : int.Parse(m.Groups[3].Value);
                int prec = string.IsNullOrEmpty(m.Groups[4].Value) ? 3 : int.Parse(m.Groups[4].Value);
                for (int r = 0; r < repeat && values != null && valIdx < values.Length; r++)
                {
                    object v = values[valIdx++];
                    string formatted;
                    if (code == ""F"") formatted = Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture).ToString(""F"" + prec, System.Globalization.CultureInfo.InvariantCulture);
                    else if (code == ""E"" || code == ""ES"" || code == ""EN"" || code == ""D"" || code == ""G"") formatted = Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture).ToString(""E"" + prec, System.Globalization.CultureInfo.InvariantCulture);
                    else if (code == ""I"") formatted = Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    else if (code == ""L"") formatted = Convert.ToBoolean(v, System.Globalization.CultureInfo.InvariantCulture) ? ""T"" : ""F"";
                    else formatted = Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);

                    if (width > 0)
                    {
                        if (code == ""A"")
                            formatted = formatted.Length > width ? formatted.Substring(0, width) : formatted.PadRight(width);
                        else if (formatted.Length > width)
                            formatted = new string('*', width);
                        else
                            formatted = formatted.PadLeft(width);
                    }
                    sb.Append(formatted);
                }
            }
        }

        private static List<string> SplitFormatTokens(string s)
        {
            var list = new List<string>();
            int p = 0, start = 0;
            char q = '\0';
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (q != '\0') { if (c == q) q = '\0'; }
                else if (c == '\'' || c == '""') q = c;
                else if (c == '(') p++;
                else if (c == ')') p = Math.Max(0, p - 1);
                else if ((c == ',' || c == '/') && p == 0)
                {
                    if (i > start) list.Add(s.Substring(start, i - start));
                    if (c == '/') list.Add(""/"");
                    start = i + 1;
                }
            }
            if (start < s.Length) list.Add(s.Substring(start));
            return list;
        }

        public static bool IsUnitOpened(int unit) { return unit == 5 || unit == 6 || unit == 0 || _units.ContainsKey(unit); }

        public static bool IsFileOpened(string file)
        {
            string full = string.IsNullOrWhiteSpace(file) ? string.Empty : Path.GetFullPath(file.Trim());
            foreach (var kvp in _units)
                if (!string.IsNullOrEmpty(kvp.Value.FilePath) && string.Equals(Path.GetFullPath(kvp.Value.FilePath), full, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public static int GetUnitForFile(string file)
        {
            string full = string.IsNullOrWhiteSpace(file) ? string.Empty : Path.GetFullPath(file.Trim());
            foreach (var kvp in _units)
                if (!string.IsNullOrEmpty(kvp.Value.FilePath) && string.Equals(Path.GetFullPath(kvp.Value.FilePath), full, StringComparison.OrdinalIgnoreCase))
                    return kvp.Key;
            return -1;
        }

        public static string GetFileNameForUnit(int unit)
        {
            UnitStream us;
            return _units.TryGetValue(unit, out us) ? (us.FilePath ?? string.Empty) : string.Empty;
        }

        public static int GetFileSize(string file)
        {
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(file.Trim())) return -1;
            return (int)new FileInfo(file.Trim()).Length;
        }

        public static int GetUnitFileSize(int unit) { return GetFileSize(GetFileNameForUnit(unit)); }

        public static bool IsEof(int unit)
        {
            UnitStream us;
            if (!_units.TryGetValue(unit, out us)) return true;
            var r = us.EnsureReader();
            return r == null || r.Peek() < 0;
        }
    }
";

        public static string BuildStandaloneRuntimeFile()
        {
            return
                "using System;\r\n" +
                "\r\n" +
                "using System.Globalization;\r\n" +
                "\r\n" +
                "using System.IO;\r\n" +
                "\r\n" +
                "namespace ConvertedFortran\r\n" +
                "{\r\n" +
                RuntimeClassCode +
                "}\r\n";
        }

        public static string BuildStandaloneFileIoFile()
        {
            return
                "using System;\r\n" +
                "using System.Collections.Generic;\r\n" +
                "using System.Globalization;\r\n" +
                "using System.IO;\r\n" +
                "using System.Text;\r\n" +
                "using System.Text.RegularExpressions;\r\n" +
                "\r\n" +
                "namespace ConvertedFortran\r\n" +
                "{\r\n" +
                FileIoClassCode +
                "}\r\n";
        }
    }
}
