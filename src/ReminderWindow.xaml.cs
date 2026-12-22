using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace SnapSink
{
    /// <summary>One window for everything that is due. It never steals the keyboard.</summary>
    public partial class ReminderWindow : Window
    {
        public DateTime? Snooze { get; private set; }
        public bool SortNow { get; private set; }

        public ReminderWindow(IReadOnlyCollection<Shot> due)
        {
            InitializeComponent();
            title.Text = L.T("Rem.Title", due.Count);
            thumbs.ItemsSource = due.Take(4);
            SizeChanged += (_, __) => { Left = SystemParameters.WorkArea.Right - ActualWidth; Top = SystemParameters.WorkArea.Bottom - ActualHeight; };
            Loaded += (_, __) => Motion.Rise(body);
        }

        void OnSort(object s, RoutedEventArgs e) { SortNow = true; Close(); }
        void OnHour(object s, RoutedEventArgs e) { Snooze = DateTime.Now.AddHours(1); Close(); }
        void OnTomorrow(object s, RoutedEventArgs e) { Snooze = Due.Tomorrow(DateTime.Now); Close(); }
        void OnClose(object s, RoutedEventArgs e) => Close();
    }
}
