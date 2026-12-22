using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnapSink;

static class Program
{
    static int failed;
    static void Check(string name, object expected, object actual)
    {
        var ok = Equals(expected, actual);
        if (!ok) failed++;
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + name + (ok ? "" : $": expected <{expected}>, got <{actual}>"));
    }

    // A screenshot stand-in: ordinary interface-size text on white.
    static byte[] Picture(string text)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 640, 300));
            dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 15, Brushes.Black, 1), new Point(20, 20));
        }
        var b = new RenderTargetBitmap(640, 300, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        return Images.ToPng(b);
    }

    const string Receipt = "ООО Ромашка\nКассовый чек\nМолоко 89.90\nХлеб 45.00\nИТОГО 134.90 руб\nИНН 7701234567";
    const string Bug = "System.NullReferenceException: Object reference not set\n   at Shop.Cart.Add(Item item) in Cart.cs:line 42\nUnhandled exception";
    const string Todo = "PROJ-142 Поправить форму входа\nИсполнитель: Анна\nПриоритет: высокий\nСрок: пятница";
    const string Chat = "Анна\nбыла в сети недавно\nПривет, ты где? 14:02\nУже еду 14:05\nОк, жду 14:06";

    [STAThread]
    static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        L.Use("ru");
        var dir = Path.Combine(Path.GetTempPath(), "snapsink-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        SynchronizationContextSetup();
        var frame = new DispatcherFrame();
        Exception crash = null;
        Dispatcher.CurrentDispatcher.InvokeAsync(async () =>
        {
            try { await All(dir); } catch (Exception e) { crash = e; } finally { frame.Continue = false; }
        });
        Dispatcher.PushFrame(frame);
        Directory.Delete(dir, true);
        if (crash != null) { Console.WriteLine("CRASH " + crash); return 1; }
        Console.WriteLine(failed == 0 ? "All passed" : failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    static void SynchronizationContextSetup() =>
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());

    static async Task All(string dir)
    {
        var cats = new State().Categories.ToList();
        string Type(string s) => Classifier.Classify(s, cats);

        Check("receipt", "receipt", Type(Receipt));
        Check("receipt en", "receipt", Type("Coffee $4.50\nSubtotal $4.50\nVAT 0.90\nTotal $5.40"));
        Check("bug", "bug", Type(Bug));
        Check("bug ru", "bug", Type("Ошибка: не удалось подключиться к серверу"));
        Check("task", "task", Type(Todo));
        Check("chat", "chat", Type(Chat));
        Check("chat en", "chat", Type("last seen today\nHey! 9:41\nThanks 9:42"));
        Check("junk", "junk", Type("Корзина\nЭтот компьютер"));
        Check("empty is junk", "junk", Type(" "));
        cats.Add(new Category { Id = "x", Keywords = "рецепт, мука" });
        Check("own keyword", "x", Type("Рецепт блинов"));
        Check("own keyword only as a whole word", "junk", Type("Мукачево"));

        var noon = new DateTime(2026, 5, 10, 12, 0, 0);
        Check("evening today", noon.Date.AddHours(19), Due.Evening(noon));
        Check("evening is over", noon.Date.AddDays(1).AddHours(19), Due.Evening(noon.AddHours(9)));
        Check("date parses", new DateTime(2026, 5, 11, 9, 30, 0), Due.Parse("11.05.2026", "9:30", noon));
        Check("past date refused", null, Due.Parse("09.05.2026", "9:30", noon));
        Check("garbage refused", null, Due.Parse("завтра", "9:30", noon));
        Check("missing time refused", null, Due.Parse("11.05.2026", "", noon));
        Check("due text", "Завтра, 9:30", Due.Describe(noon.Date.AddDays(1).AddHours(9.5), noon).Replace("09:", "9:"));

        Check("folder name is safe", "a_b_c", Category.SafeName("a/b:c. "));
        Check("folder name cannot climb up", "_", Category.SafeName(".."));
        foreach (var pair in L.All) if (pair.Length != 2 || pair.Any(string.IsNullOrWhiteSpace)) Check("translated: " + pair[0], true, false);

        // The whole path on real files
        var engine = new Engine(Path.Combine(dir, "data"));
        engine.Load();
        engine.State.Sources.Clear();
        engine.SetBaseFolder(Path.Combine(dir, "base"));
        var shots = Path.Combine(dir, "shots");
        Directory.CreateDirectory(shots);
        foreach (var (name, text) in new[] { ("receipt", Receipt), ("bug", Bug), ("task", Todo), ("chat", Chat) })
        {
            var file = Path.Combine(shots, name + ".png");
            File.WriteAllBytes(file, Picture(text));
            await engine.AddFile(file);
            Check("OCR then type: " + name, name, engine.Shots[0].CategoryId);
            if (engine.Shots[0].CategoryId != name) Console.WriteLine(engine.Shots[0].Text);
        }
        var copy = Path.Combine(shots, "copy.png");
        File.Copy(Path.Combine(shots, "bug.png"), copy);
        await engine.AddFile(copy);
        Check("duplicate ignored", 4, engine.Shots.Count);

        var receipt = engine.Shots.Single(s => s.CategoryId == "receipt");
        var target = receipt.Category.Folder;
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "receipt.png"), "existing");
        Check("filed", true, engine.MoveToFolder(receipt));
        Check("existing file kept", "existing", File.ReadAllText(Path.Combine(target, "receipt.png")));
        Check("moved next to it", true, File.Exists(Path.Combine(target, "receipt (2).png")));
        engine.Forget(receipt);

        var task = engine.Shots.Single(s => s.CategoryId == "task");
        var when = DateTime.Now.AddDays(5);
        engine.SetDue(new[] { task }, when);
        engine.SetCategory(task, engine.State.Categories.First(c => c.Id == "bug"));
        Check("own reminder survives a type change", when, task.DueAt);

        engine.AddCategory();
        var own = engine.State.Categories.Last();
        own.Name = "Рецепты";
        engine.SetCategory(task, own);
        engine.Load();
        Check("reload: shots", 3, engine.Shots.Count);
        Check("reload: own type", "Рецепты", engine.Shots.Single(s => s.FilePath.EndsWith("task.png")).Category.Name);
        Check("reload: reminder", when.ToString("s"), engine.Shots.Single(s => s.FilePath.EndsWith("task.png")).DueAt?.ToString("s"));
        engine.RemoveCategory(engine.State.Categories.Last());
        Check("removed type falls back to junk", "junk", engine.Shots.Single(s => s.FilePath.EndsWith("task.png")).Category.Id);

        File.Delete(Path.Combine(shots, "chat.png"));
        engine.DropMissing();
        Check("deleted by hand is forgotten", 2, engine.Shots.Count);

        File.WriteAllText(Path.Combine(dir, "data", "data.json"), "{ broken");
        var bad = engine.Load();
        Check("damaged data set aside", true, bad != null && File.Exists(bad));
    }
}
