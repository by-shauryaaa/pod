using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Calendar;

static partial class Program
{
    static void RunUiCalendarOverlapTest()
    {
        var app = CreateTestApp();
        var now = new DateTimeOffset(2026, 10, 16, 10, 50, 0, TimeSpan.FromHours(5.5));
        var starts = now;
        var module = (CalendarModule)ModuleRegistry.Get("calendar")!;
        module.UseServices(new CalendarServices
        {
            Secrets = new AgyPet.Security.MemorySecretStore(), Now = () => now,
            Zone = () => TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"),
            Culture = () => new System.Globalization.CultureInfo("en-US", false), UseSystemEvents = false,
            OpenUri = _ => { }, ShowReminder = (_, _, _, _, _) => { }, RemoveReminder = _ => { }
        });
        SettingsService.Instance.DeveloperMode = true; // unlocks Calendar
        SettingsService.Instance.CalendarEnabled = true;
        SettingsService.Instance.EnableAntigravity = false;
        var window = CreateQuietPod();
        var card = window.GetCard("calendar")!;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        CalendarEvent Event(string key, string title, DateTimeOffset start) => new()
        {
            InstanceKey = key, AccountId = "demo", CalendarId = "classes", Title = title,
            StartUtc = start, EndUtc = start + TimeSpan.FromMinutes(50)
        };
        var events = new List<CalendarEvent>
        {
            Event("primary", "PS", starts - TimeSpan.FromSeconds(119)),
            Event("secondary", "Second class with a long title", starts)
        };
        void SetEvents() => typeof(CalendarModule).GetField("_demoEvents", flags)!.SetValue(module, events.ToList());
        T Element<T>(string name) where T : FrameworkElement => (T)((CalendarCardView)card.ActiveView).FindName(name);
        void Save()
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth),
                (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var drawing = backdrop.RenderOpen())
                drawing.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, window.ActualWidth, window.ActualHeight));
            bitmap.Render(backdrop); bitmap.Render(window);
            var shell = (Border)window.FindName("ShellBorder");
            int left = (int)Math.Max(0, Canvas.GetLeft(shell) - 12);
            var crop = new System.Windows.Media.Imaging.CroppedBitmap(bitmap,
                new Int32Rect(left, 0, (int)Math.Min(window.ActualWidth - left, shell.ActualWidth + 24), (int)window.ActualHeight));
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(crop));
            System.IO.Directory.CreateDirectory("Tests/Output");
            using var file = System.IO.File.Create("Tests/Output/calendar-overlap-expanded.png"); encoder.Save(file);
        }
        int phase = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var total = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        module.ShowDemo(CalendarDemoKind.Overlap);
        SetEvents(); module.Evaluate();
        timer.Tick += (_, _) =>
        {
            Check(total.Elapsed.TotalSeconds < 20, "Calendar overlap UI sequence did not time out");
            if (clock.Elapsed.TotalMilliseconds < 400 || window.IsAnimating) return;
            switch (phase)
            {
                case 0:
                    Check(Element<TextBlock>("NormalPhase").Text == "Starting now +1", "Two eligible events show +1 before hover");
                    // A phase boundary can pass during the hover delay. Both events are still running.
                    now += TimeSpan.FromSeconds(2);
                    module.SetHovered(true);
                    break;
                case 1:
                    var also = Element<TextBlock>("AlsoText");
                    Check(also.Visibility == Visibility.Visible && also.Text.Contains("Second class"),
                        "Hover must retain the extra running event advertised by +1 across a notification phase boundary");
                    Check(Element<TextBlock>("ExpandedTitle").Text == "PS", "Hover retains the advertised primary event");
                    Console.WriteLine("Verified both advertised events remain readable across a notification phase boundary during hover.");
                    module.SetHovered(false);
                    Check(module.CurrentResult!.Primary!.Event.InstanceKey == "secondary" && module.CurrentResult.Others.Count == 0,
                        "Leaving hover immediately resumes normal notification eligibility");
                    now = starts; module.Evaluate(); module.SetHovered(true);
                    events.RemoveAt(1); SetEvents(); module.Evaluate();
                    break;
                case 2:
                    Check(Element<TextBlock>("AlsoText").Visibility == Visibility.Collapsed && module.CurrentResult!.Others.Count == 0,
                        "Cancelled events disappear while hovering rather than remaining in the held list");
                    module.SetHovered(false);
                    now = starts;
                    for (int i = 1; i <= 14; i++) events.Add(Event("extra-" + i, $"Additional class {i:00} with a long title", starts));
                    SetEvents(); module.Evaluate();
                    break;
                case 3:
                    Check(Element<TextBlock>("NormalPhase").Text == "Starting now +14", "Count includes all additional events");
                    module.SetHovered(true);
                    break;
                case 4:
                    var text = Element<TextBlock>("AlsoText");
                    Check(Enumerable.Range(1, 14).All(i => text.Text.Contains($"Additional class {i:00}")),
                        "Expanded card names every additional event rather than hiding them behind another count");
                    var scroll = Element<ScrollViewer>("AdditionalEventsScroll");
                    Check(text.TextWrapping == TextWrapping.Wrap && scroll.ScrollableHeight > 0 && scroll.ActualHeight <= 131,
                        "Long titles wrap and a large event list remains scrollable within the card");
                    Save();
                    events[14] = Event("extra-14", "Moved class", starts.AddDays(1));
                    SetEvents(); module.Evaluate();
                    Check(!module.CurrentResult!.Others.Any(p => p.Event.InstanceKey == "extra-14"),
                        "Rescheduled events leave the hovered list immediately");
                    SettingsService.Instance.UpdateCalendar(c => c.PrivacyMode = true); module.Evaluate();
                    break;
                case 5:
                    Check(Element<TextBlock>("ExpandedTitle").Text == "Busy" && Element<TextBlock>("AlsoText").Text == ""
                        && Element<ScrollViewer>("AdditionalEventsScroll").Visibility == Visibility.Collapsed,
                        "Privacy immediately clears all additional titles");
                    SettingsService.Instance.UpdateCalendar(c => c.PrivacyMode = false);
                    now = starts + TimeSpan.FromMinutes(50); module.Evaluate();
                    break;
                case 6:
                    Check(module.Presentation.Visibility == CardVisibility.Hidden,
                        "Ended events are released even while hovering; normal notification visibility resumes");
                    timer.Stop(); module.StopDemo(); window.Close(); phase++; return;
            }
            phase++; clock.Restart();
        };
        timer.Start(); app.Run(window);
        Check(phase == 7, "Calendar overlap sequence completed");
        Console.WriteLine("Calendar overlap UI: +1 hover boundary, selection retention, cancellation, every extra event, wrapping, scrolling, privacy and event expiry passed.");
    }
}
