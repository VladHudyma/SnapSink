using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace SnapSink
{
    public partial class MainWindow : Window
    {
        class FilterChip
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public int Count { get; set; }
            public override string ToString() => Name + " " + Count; // read aloud by screen readers
        }

        readonly Engine engine;
        readonly ICollectionView view;
        string filter;      // category id, null for all
        bool updating;      // selections made by code, not by the user

        Shot Current => cards.SelectedItem as Shot;

        public MainWindow(Engine engine)
        {
            this.engine = engine;
            InitializeComponent();
            SourceInitialized += (_, __) => Native.RoundCorners(this);

            view = CollectionViewSource.GetDefaultView(engine.Shots);
            view.Filter = o => filter == null || ((Shot)o).Category.Id == filter;
            cards.ItemsSource = view;
            types.ItemsSource = engine.State.Categories;
            settings.Attach(engine, () => ShowSettings(false));

            engine.Notice += ShowNotice;
            engine.Shots.CollectionChanged += (_, e) =>
            {
                RefreshFilters();
                if (e.NewItems != null) Dispatcher.InvokeAsync(() => Motion.Rise(cards.ItemContainerGenerator.ContainerFromItem(e.NewItems[0]) as UIElement));
            };
            RefreshFilters();
        }

        // ---------- list ----------

        void RefreshFilters()
        {
            updating = true;
            var chips = new List<FilterChip> { new FilterChip { Name = L.T("All"), Count = engine.Shots.Count } };
            chips.AddRange(engine.State.Categories.Select(c => new FilterChip { Id = c.Id, Name = c.Name, Count = engine.Shots.Count(s => s.Category.Id == c.Id) }));
            filters.ItemsSource = chips;
            filters.SelectedItem = chips.FirstOrDefault(c => c.Id == filter) ?? chips[0];
            filter = ((FilterChip)filters.SelectedItem).Id;
            updating = false;
            empty.Visibility = view.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnFilter(object s, SelectionChangedEventArgs e)
        {
            if (updating || !(filters.SelectedItem is FilterChip chip)) return;
            filter = chip.Id;
            view.Refresh();
            empty.Visibility = view.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnSelect(object s, SelectionChangedEventArgs e)
        {
            var wasHidden = detail.Visibility != Visibility.Visible;
            detail.DataContext = Current;
            detail.Visibility = Current == null ? Visibility.Collapsed : Visibility.Visible;
            customDate.Visibility = Visibility.Collapsed;
            if (Current == null) return;
            preview.Source = Images.Load(Current.FilePath, 640);
            updating = true;
            types.SelectedItem = Current.Category;
            updating = false;
            if (wasHidden) Motion.SlideIn(detail);
        }

        public void ShowFirstDue()
        {
            ShowSettings(false);
            filter = null;
            RefreshFilters();
            view.Refresh();
            cards.SelectedItem = engine.Shots.Where(s => s.IsDue).OrderBy(s => s.DueAt).FirstOrDefault();
            if (Current != null) cards.ScrollIntoView(Current);
        }

        /// <summary>After a language change: rebuild what is not bound to resources.</summary>
        public void Relabel() => RefreshFilters();

        // ---------- decisions ----------

        void OnCardKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) OnFile(s, e);
            else if (e.Key == Key.Delete) OnDiscard(s, e);
            else return;
            e.Handled = true;
        }

        void OnFile(object s, RoutedEventArgs e)
        {
            var shot = Current;
            if (shot != null && engine.MoveToFolder(shot)) Leave(shot, Motion.Shrink);
        }

        void OnDiscard(object s, RoutedEventArgs e)
        {
            var shot = Current;
            if (shot != null && engine.Discard(shot)) Leave(shot, card => Motion.Shred(card, shredder));
        }

        /// <summary>Plays the exit, removes the shot and selects its neighbour, so a pile is sorted without the mouse.</summary>
        void Leave(Shot shot, Action<FrameworkElement> exit)
        {
            var index = cards.SelectedIndex;
            if (Motion.Enabled && cards.ItemContainerGenerator.ContainerFromItem(shot) is FrameworkElement card && card.IsVisible) exit(card);
            cards.SelectedIndex = index + 1 < cards.Items.Count ? index + 1 : index - 1;
            engine.Forget(shot);
            if (Current == null) return;
            cards.UpdateLayout();
            (cards.ItemContainerGenerator.ContainerFromIndex(cards.SelectedIndex) as UIElement)?.Focus();
        }

        void OnType(object s, SelectionChangedEventArgs e)
        {
            if (updating || Current == null || !(types.SelectedItem is Category c)) return;
            engine.SetCategory(Current, c);
            RefreshFilters();
        }

        void OnOpen(object s, RoutedEventArgs e)
        {
            if (Current == null || !File.Exists(Current.FilePath)) return;
            try { Process.Start(Current.FilePath); }
            catch (Win32Exception ex) { ShowNotice(L.T("Failed", ex.Message)); }
        }

        void OnCopy(object s, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(Current?.Text)) { ShowNotice(L.T("NoText")); return; }
            try { Clipboard.SetDataObject(Current.Text.Replace("\n", Environment.NewLine), true); ShowNotice(L.T("Copied")); }
            catch (System.Runtime.InteropServices.ExternalException ex) { ShowNotice(L.T("Failed", ex.Message)); }
        }

        // ---------- reminder ----------

        void OnRemind(object s, RoutedEventArgs e)
        {
            var now = DateTime.Now;
            DateTime? due = null;
            switch ((string)((Button)s).Tag)
            {
                case "hour": due = now.AddHours(1); break;
                case "evening": due = Due.Evening(now); break;
                case "tomorrow": due = Due.Tomorrow(now); break;
            }
            SetDue(due);
        }

        void SetDue(DateTime? due)
        {
            if (Current == null) return;
            engine.SetDue(new[] { Current }, due);
            customDate.Visibility = Visibility.Collapsed;
        }

        void OnCustomDate(object s, RoutedEventArgs e)
        {
            var d = Current?.DueAt > DateTime.Now ? Current.DueAt.Value : Due.Tomorrow(DateTime.Now);
            date.Text = d.ToString("d", L.Culture);
            time.Text = d.ToString("t", L.Culture);
            customDate.Visibility = Visibility.Visible;
            customDate.UpdateLayout();
            customDate.BringIntoView();
            date.Focus();
            date.SelectAll();
        }

        void OnDateKey(object s, KeyEventArgs e) { if (e.Key == Key.Enter) OnSetDate(s, e); }

        void OnSetDate(object s, RoutedEventArgs e)
        {
            var due = Due.Parse(date.Text, time.Text, DateTime.Now);
            if (due == null) ShowNotice(L.T("BadDate", Due.Tomorrow(DateTime.Now).ToString("g", L.Culture)));
            else SetDue(due);
        }

        // ---------- window ----------

        void ShowNotice(string text)
        {
            noticeText.Text = text;
            Motion.Flash(notice);
        }

        public void ShowSettings(bool on)
        {
            if (on == settings.IsVisible) return;
            if (on) settings.Refresh();
            else { RefreshFilters(); view.Refresh(); }
            settings.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            home.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            Motion.Rise(on ? (UIElement)settings : home);
        }

        void OnSettings(object s, RoutedEventArgs e) => ShowSettings(!settings.IsVisible);
        void OnClose(object s, RoutedEventArgs e) => Close();
        void OnMinimize(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void OnMaximize(object s, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
}
