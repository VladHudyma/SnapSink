using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapSink
{
    [DataContract]
    public abstract class Bindable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public void Raise(params string[] names)
        {
            foreach (var n in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        }
    }

    [DataContract]
    public class Category : Bindable
    {
        public static readonly string[] BuiltIn = { "receipt", "bug", "task", "chat", "junk" };
        public const string Junk = "junk";

        [DataMember] public string Id { get; set; }
        [DataMember] string name;
        [DataMember] string folder;
        [DataMember] string keywords;
        [DataMember] int remindHours;

        public bool IsCustom => !BuiltIn.Contains(Id);
        string DefaultName => L.T(IsCustom ? "Type.new" : "Type." + Id);

        /// <summary>Built-in types keep a null name until renamed, so they follow the language.</summary>
        public string Name
        {
            get => string.IsNullOrWhiteSpace(name) ? DefaultName : name;
            set { name = value?.Trim() == DefaultName ? null : value?.Trim(); Raise(nameof(Name), nameof(Folder)); }
        }

        public string Folder
        {
            get => folder ?? Path.Combine(State.Current.BaseFolder, SafeName(Name));
            set { folder = value; Raise(nameof(Folder)); }
        }

        /// <summary>The end of the path says where a shot goes; the start is the same for everyone.</summary>
        public string ShortFolder => Path.Combine(Path.GetFileName(Path.GetDirectoryName(Folder)) ?? "", Path.GetFileName(Folder) is var n && n != "" ? n : Folder);

        public string Keywords
        {
            get => keywords ?? "";
            set { keywords = value; Raise(nameof(Keywords)); }
        }

        public int RemindHours
        {
            get => remindHours;
            set { remindHours = Math.Max(0, Math.Min(value, 24 * 365)); Raise(nameof(RemindHours)); }
        }

        public Geometry Icon => (Geometry)(Application.Current.TryFindResource("I." + Id)
                                           ?? Application.Current.FindResource("I.custom"));

        public override string ToString() => Name; // read aloud by screen readers

        public static string SafeName(string s)
        {
            var clean = string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).TrimEnd('.', ' ');
            return clean == "" ? "_" : clean;
        }
    }

    [DataContract]
    public class Shot : Bindable
    {
        [DataMember] string path;
        [DataMember] string categoryId;
        [DataMember] DateTime? dueAt;
        [DataMember] public string Hash { get; set; }
        [DataMember] public string Text { get; set; }
        [DataMember] public DateTime CapturedAt { get; set; }
        [DataMember] public DateTime? RemindedAt { get; set; }
        /// <summary>The user picked the time, so changing the type must not overwrite it.</summary>
        [DataMember] public bool CustomDue { get; set; }
        /// <summary>The file is our own copy; it is replaced if the same shot also arrives as a file.</summary>
        [DataMember] public bool FromClipboard { get; set; }

        public string FilePath { get => path; set { path = value; Raise(nameof(FilePath)); } }

        public string CategoryId
        {
            get => categoryId;
            set { categoryId = value; Raise(nameof(CategoryId), nameof(Category)); }
        }

        public DateTime? DueAt
        {
            get => dueAt;
            set { dueAt = value; RemindedAt = null; Raise(nameof(DueAt), nameof(DueText), nameof(IsDue)); }
        }

        public Category Category => State.Current.Categories.FirstOrDefault(c => c.Id == CategoryId)
                                    ?? State.Current.Categories.First(c => c.Id == SnapSink.Category.Junk);

        public bool IsDue => DueAt <= DateTime.Now;
        public string DueText => Due.Describe(DueAt, DateTime.Now);
        public string Snippet => string.IsNullOrWhiteSpace(Text) ? L.T("NoText") : string.Join(" ", Text.Split('\n').Take(4));

        // shortcut: every pending shot keeps its thumbnail (~200 KB), virtualize the grid if people hoard 1000+
        ImageSource thumb;
        public ImageSource Thumb => thumb ?? (thumb = Images.Load(FilePath, 360));
    }

    [DataContract]
    public class State
    {
        public static State Current { get; set; } = new State();

        [DataMember] public string Language { get; set; }
        [DataMember] public bool AnyImage { get; set; }
        [DataMember] public bool TrayHintShown { get; set; }
        [DataMember] public string BaseFolder { get; set; }
        [DataMember] public ObservableCollection<string> Sources { get; set; }
        [DataMember] public ObservableCollection<Category> Categories { get; set; }
        [DataMember] public ObservableCollection<Shot> Shots { get; set; }

        public State() => FillDefaults();

        /// <summary>Also runs after loading: a file from an older version may lack fields.</summary>
        [OnDeserialized]
        void OnLoaded(StreamingContext _) => FillDefaults();

        void FillDefaults()
        {
            Language = Language ?? L.SystemLang();
            BaseFolder = BaseFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SnapSink");
            Sources = Sources ?? new ObservableCollection<string>(new[] { Native.ScreenshotsFolder() }.Where(p => p != null));
            Shots = Shots ?? new ObservableCollection<Shot>();
            Categories = Categories ?? new ObservableCollection<Category>();
            var hours = new Dictionary<string, int> { ["receipt"] = 72, ["bug"] = 24, ["task"] = 24, ["chat"] = 24, ["junk"] = 24 };
            foreach (var id in Category.BuiltIn.Where(id => Categories.All(c => c.Id != id)))
                Categories.Add(new Category { Id = id, RemindHours = hours[id] });
        }
    }

    public static class Due
    {
        public static DateTime Evening(DateTime now) => now.Hour < 19 ? now.Date.AddHours(19) : now.Date.AddDays(1).AddHours(19);
        public static DateTime Tomorrow(DateTime now) => now.Date.AddDays(1).AddHours(9);

        /// <summary>Null unless both fields parse and the moment is still ahead.</summary>
        public static DateTime? Parse(string date, string time, DateTime now) =>
            DateTime.TryParse(date?.Trim() + " " + time?.Trim(), L.Culture, System.Globalization.DateTimeStyles.None, out var d)
            && !string.IsNullOrWhiteSpace(date) && !string.IsNullOrWhiteSpace(time) && d > now ? d : (DateTime?)null;

        public static string Describe(DateTime? due, DateTime now)
        {
            if (due == null) return L.T("DueNone");
            var d = due.Value;
            if (d <= now) return L.T("DueNow");
            var day = d.Date == now.Date ? L.T("Today")
                    : d.Date == now.Date.AddDays(1) ? L.T("Tomorrow")
                    : d.ToString(d.Year == now.Year ? "d MMM" : "d MMM yyyy", L.Culture);
            return day + ", " + d.ToString("t", L.Culture);
        }
    }

    public static class Images
    {
        static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp" };
        public static bool IsImage(string path) => Extensions.Contains(Path.GetExtension(path)?.ToLowerInvariant());

        /// <summary>Loads without keeping the file locked. Returns null if the file is gone or unreadable.</summary>
        public static BitmapImage Load(string path, int width)
        {
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var b = new BitmapImage();
                    b.BeginInit();
                    b.CacheOption = BitmapCacheOption.OnLoad;
                    b.DecodePixelWidth = width;
                    b.StreamSource = file;
                    b.EndInit();
                    b.Freeze();
                    return b;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException
                                      || e is ArgumentException || e is System.Runtime.InteropServices.COMException) { return null; }
        }

        /// <summary>Hash of the pixels, so one shot matches itself in the clipboard and on disk.</summary>
        public static string Hash(byte[] file)
        {
            using (var ms = new MemoryStream(file))
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                var bgr = new FormatConvertedBitmap(frame, PixelFormats.Bgr24, null, 0);
                var stride = (bgr.PixelWidth * 3 + 3) & ~3;
                var pixels = new byte[stride * bgr.PixelHeight];
                bgr.CopyPixels(pixels, stride, 0);
                return bgr.PixelWidth + "x" + bgr.PixelHeight + ":" + Convert.ToBase64String(sha.ComputeHash(pixels));
            }
        }

        public static byte[] ToPng(BitmapSource image)
        {
            // Clipboard bitmaps often carry a zeroed alpha channel; without this the shot is transparent.
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0)));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }
    }
}
