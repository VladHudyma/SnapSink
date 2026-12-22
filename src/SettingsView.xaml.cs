using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SnapSink
{
    public partial class SettingsView : UserControl
    {
        Engine engine;
        Action back;

        public SettingsView() => InitializeComponent();

        public void Attach(Engine engine, Action back)
        {
            this.engine = engine;
            this.back = back;
            sources.ItemsSource = engine.State.Sources;
            categories.ItemsSource = engine.State.Categories;
        }

        public void Refresh()
        {
            languages.SelectedItem = languages.Items.Cast<ListBoxItem>().First(i => (string)i.Tag == L.Lang);
            autostart.IsChecked = App.Autostart;
            anyImage.IsChecked = engine.State.AnyImage;
            baseFolder.Text = engine.State.BaseFolder;
            var langs = Ocr.Languages;
            ocr.Text = langs.Length == 0 ? L.T("Ocr.None") : L.T("Ocr.Has", string.Join(", ", langs));
            ocrHelp.Visibility = Ocr.HasRuAndEn ? Visibility.Collapsed : Visibility.Visible;
        }

        static T Item<T>(object sender) => (T)((FrameworkElement)sender).DataContext;
        string Pick(string start) => Native.PickFolder(Window.GetWindow(this), start);

        void OnBack(object s, RoutedEventArgs e)
        {
            // Text boxes save when they lose focus; hiding the view alone does not guarantee that.
            System.Windows.Input.Keyboard.ClearFocus();
            back();
        }

        void OnLanguage(object s, SelectionChangedEventArgs e)
        {
            if (engine == null || !(languages.SelectedItem is ListBoxItem i)) return;
            ((App)Application.Current).SetLanguage((string)i.Tag);
            if (IsVisible) Refresh();
        }

        void OnAutostart(object s, RoutedEventArgs e) => App.Autostart = autostart.IsChecked == true;
        void OnAnyImage(object s, RoutedEventArgs e) { engine.State.AnyImage = anyImage.IsChecked == true; engine.Save(); }

        void OnAddSource(object s, RoutedEventArgs e) { if (Pick(engine.State.Sources.LastOrDefault()) is string p) engine.AddSource(p); }
        void OnRemoveSource(object s, RoutedEventArgs e) => engine.RemoveSource(Item<string>(s));

        void OnChooseBase(object s, RoutedEventArgs e)
        {
            if (!(Pick(engine.State.BaseFolder) is string p)) return;
            engine.SetBaseFolder(p);
            baseFolder.Text = p;
        }

        void OnChooseFolder(object s, RoutedEventArgs e)
        {
            var c = Item<Category>(s);
            if (Pick(c.Folder) is string p) c.Folder = p;
        }

        void OnAddCategory(object s, RoutedEventArgs e) => engine.AddCategory();
        void OnRemoveCategory(object s, RoutedEventArgs e) => engine.RemoveCategory(Item<Category>(s));
        void OnOpenLanguages(object s, RoutedEventArgs e) => Process.Start("ms-settings:regionlanguage");
    }
}
