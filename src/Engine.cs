using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SnapSink
{
    /// <summary>Catches shots, keeps the pending list and carries out decisions. Lives on the UI thread.</summary>
    public sealed class Engine : IDisposable
    {
        readonly string dataFile;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly SemaphoreSlim gate = new SemaphoreSlim(1);
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        readonly HashSet<string> ownWrites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HwndSource clipboard;

        public State State => State.Current;
        public ObservableCollection<Shot> Shots => State.Shots;
        public event Action<string> Notice;

        public Engine(string dataDir)
        {
            Directory.CreateDirectory(dataDir);
            dataFile = Path.Combine(dataDir, "data.json");
        }

        /// <summary>Returns the path of the set-aside file if the data was damaged, otherwise null.</summary>
        public string Load()
        {
            string bad = null;
            State.Current = new State();
            if (File.Exists(dataFile))
            {
                try
                {
                    using (var f = File.OpenRead(dataFile)) State.Current = (State)Json.ReadObject(f);
                }
                catch (Exception e) when (e is SerializationException || e is System.Xml.XmlException || e is FormatException)
                {
                    bad = dataFile + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bad";
                    File.Move(dataFile, bad);
                }
            }
            foreach (var c in State.Categories) c.PropertyChanged += OnCategoryChanged;
            return bad;
        }

        static DataContractJsonSerializer Json => new DataContractJsonSerializer(typeof(State));

        public void Save()
        {
            // Write aside, then swap: a crash or full disk cannot leave half a file.
            var tmp = dataFile + ".tmp";
            try
            {
                using (var f = File.Create(tmp)) Json.WriteObject(f, State);
                if (File.Exists(dataFile)) File.Replace(tmp, dataFile, null); else File.Move(tmp, dataFile);
            }
            catch (Exception e) when (IsFileError(e)) { Fail(e); }
        }

        static bool IsFileError(Exception e) => e is IOException || e is UnauthorizedAccessException;
        void Fail(Exception e) => Notice?.Invoke(L.T("Failed", e.Message));

        // ---------- catching ----------

        public void Start()
        {
            DropMissing();
            Watch();
            clipboard = new HwndSource(new HwndSourceParameters("SnapSink clipboard") { ParentWindow = Native.HWND_MESSAGE, WindowStyle = 0 });
            clipboard.AddHook(OnMessage);
            Native.AddClipboardFormatListener(clipboard.Handle);
        }

        /// <summary>Forgets shots deleted by hand. A missing folder may be an unplugged drive, so those stay.</summary>
        public void DropMissing()
        {
            var gone = Shots.Where(s => Directory.Exists(Path.GetDirectoryName(s.FilePath)) && !File.Exists(s.FilePath)).ToList();
            foreach (var s in gone) Shots.Remove(s);
            if (gone.Count > 0) Save();
        }

        void Watch()
        {
            foreach (var w in watchers) w.Dispose();
            watchers.Clear();
            foreach (var dir in State.Sources.Where(Directory.Exists))
            {
                try
                {
                    var w = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName };
                    w.Created += (_, e) => ui.InvokeAsync(() => AddFile(e.FullPath));
                    w.Renamed += (_, e) => ui.InvokeAsync(() => OnRenamed(e.OldFullPath, e.FullPath));
                    w.Error += (_, e) => ui.InvokeAsync(Watch);
                    w.EnableRaisingEvents = true;
                    watchers.Add(w);
                }
                catch (Exception e) when (IsFileError(e) || e is ArgumentException) { Fail(e); }
            }
        }

        void OnRenamed(string from, string to)
        {
            var shot = Shots.FirstOrDefault(s => string.Equals(s.FilePath, from, StringComparison.OrdinalIgnoreCase));
            if (shot != null) { shot.FilePath = to; Save(); }
            else if (!Images.IsImage(from)) _ = AddFile(to); // a tool finished its temporary file
        }

        IntPtr OnMessage(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            // Later, not inside the message: the sender may still hold the clipboard.
            if (msg == Native.WM_CLIPBOARDUPDATE) ui.InvokeAsync(AddFromClipboard, DispatcherPriority.Background);
            return IntPtr.Zero;
        }

        async Task AddFromClipboard()
        {
            byte[] png = null;
            for (var attempt = 0; attempt < 5 && png == null; attempt++)
            {
                try
                {
                    if (!Clipboard.ContainsImage() || Clipboard.ContainsFileDropList()) return;
                    if (!State.AnyImage && !Native.ClipboardIsFromShotTool()) return;
                    if (Clipboard.GetData("PNG") is MemoryStream s)
                        png = Images.ToPng(BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0]);
                    else if (Clipboard.GetImage() is BitmapSource image) png = Images.ToPng(image);
                }
                catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException || e is NotSupportedException || e is IOException) { }
                if (png == null) await Task.Delay(100); // another program is holding the clipboard
            }
            if (png != null) await Add(png, null);
        }

        public async Task AddFile(string path)
        {
            if (ownWrites.Remove(path) || !Images.IsImage(path)) return;
            // The event fires when the file appears, often before it is fully written.
            for (var attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    await Task.Run(() => Images.Hash(bytes)); // throws while the picture is incomplete
                    await Add(bytes, path);
                    return;
                }
                catch (FileNotFoundException) { return; }
                catch (Exception e) when (IsFileError(e) || e is NotSupportedException || e is FormatException || e is ArgumentException
                                          || e is System.Runtime.InteropServices.COMException) { await Task.Delay(250); }
            }
        }

        async Task Add(byte[] bytes, string path)
        {
            await gate.WaitAsync();
            try
            {
                var hash = await Task.Run(() => Images.Hash(bytes));
                var same = Shots.FirstOrDefault(s => s.Hash == hash);
                if (same != null)
                {
                    if (path == null || string.Equals(path, same.FilePath, StringComparison.OrdinalIgnoreCase)) return;
                    if (same.FromClipboard || !File.Exists(same.FilePath))
                    {
                        // Windows 11 puts a shot in the clipboard and then saves it too: keep its file, drop our copy.
                        if (same.FromClipboard) File.Delete(same.FilePath);
                        same.FilePath = path;
                        same.FromClipboard = false;
                        Save();
                    }
                    return;
                }

                var fromClipboard = path == null;
                if (fromClipboard)
                {
                    path = FreePath(State.BaseFolder, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
                    MarkOwn(path);
                    File.WriteAllBytes(path, bytes);
                }

                string text;
                try { text = await Task.Run(() => Ocr.Read(bytes)); }
                catch (Exception e) { text = ""; Fail(e); } // the shot matters more than its text

                var shot = new Shot
                {
                    FilePath = path, Hash = hash, Text = text, CapturedAt = DateTime.Now, FromClipboard = fromClipboard,
                    CategoryId = Classifier.Classify(text, State.Categories),
                };
                shot.DueAt = DefaultDue(shot);
                Shots.Insert(0, shot);
                Save();
            }
            catch (Exception e) when (IsFileError(e)) { Fail(e); }
            finally { gate.Release(); }
        }

        void MarkOwn(string path)
        {
            if (watchers.Any(w => string.Equals(w.Path.TrimEnd('\\'), Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase)))
                ownWrites.Add(path);
        }

        /// <summary>Creates the folder if needed and never points at an existing file.</summary>
        public static string FreePath(string dir, string fileName)
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, fileName);
            for (var i = 2; File.Exists(path); i++)
                path = Path.Combine(dir, Path.GetFileNameWithoutExtension(fileName) + " (" + i + ")" + Path.GetExtension(fileName));
            return path;
        }

        // ---------- decisions ----------

        static DateTime? DefaultDue(Shot s) =>
            s.Category.RemindHours == 0 ? (DateTime?)null : DateTime.Now.AddHours(s.Category.RemindHours);

        public void SetCategory(Shot s, Category c)
        {
            if (s.CategoryId == c.Id) return;
            s.CategoryId = c.Id;
            if (!s.CustomDue) s.DueAt = DefaultDue(s);
            Save();
        }

        public void SetDue(IEnumerable<Shot> shots, DateTime? due)
        {
            foreach (var s in shots) { s.CustomDue = true; s.DueAt = due; }
            Save();
        }

        /// <summary>Moves the file to its type's folder. False if that failed; the shot then stays pending.</summary>
        public bool MoveToFolder(Shot s)
        {
            var dir = s.Category.Folder;
            try
            {
                if (!string.Equals(Path.GetDirectoryName(s.FilePath), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    var target = FreePath(dir, Path.GetFileName(s.FilePath));
                    MarkOwn(target);
                    File.Move(s.FilePath, target);
                }
            }
            catch (Exception e) when (IsFileError(e) || e is ArgumentException || e is NotSupportedException) { Fail(e); return false; }
            Notice?.Invoke(L.T("Filed", dir));
            return true;
        }

        /// <summary>Sends the file to the Recycle Bin. False if the user or Windows refused.</summary>
        public bool Discard(Shot s)
        {
            try
            {
                // AllDialogs: where there is no Recycle Bin (network drives) Windows asks instead of erasing silently.
                if (File.Exists(s.FilePath))
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(s.FilePath,
                        Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
            catch (OperationCanceledException) { return false; }
            catch (Exception e) when (IsFileError(e)) { Fail(e); return false; }
            Notice?.Invoke(L.T("Discarded"));
            return true;
        }

        public void Forget(Shot s) { Shots.Remove(s); Save(); }

        // ---------- settings ----------

        void OnCategoryChanged(object sender, PropertyChangedEventArgs e) => Save();

        public void AddCategory()
        {
            var c = new Category { Id = Guid.NewGuid().ToString("N"), RemindHours = 24 };
            c.PropertyChanged += OnCategoryChanged;
            State.Categories.Add(c);
            Save();
        }

        public void RemoveCategory(Category c)
        {
            State.Categories.Remove(c);
            foreach (var s in Shots.Where(s => s.CategoryId == c.Id)) s.CategoryId = Category.Junk;
            Save();
        }

        public void SetBaseFolder(string path)
        {
            State.BaseFolder = path;
            foreach (var c in State.Categories) c.Raise(nameof(Category.Folder));
            Save();
        }

        public void AddSource(string path)
        {
            if (State.Sources.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
            State.Sources.Add(path);
            Watch();
            Save();
        }

        public void RemoveSource(string path) { State.Sources.Remove(path); Watch(); Save(); }

        public void Dispose()
        {
            foreach (var w in watchers) w.Dispose();
            if (clipboard == null) return;
            Native.RemoveClipboardFormatListener(clipboard.Handle);
            clipboard.Dispose();
        }
    }
}
