using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Dictation;

static partial class DictationTests
{
    // The card in every state and both looks, moving for real and photographed on the way: --ui-dictation-pill. Pictures go to obj.
    public static void PillUi()
    {
        using var fresh = FreshPc(out _);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var module = (DictationModule)AgyPet.Modules.ModuleRegistry.Get(DictationModule.ModuleId)!;
        FakeMic mic = null!; module.CreateMic = _ => mic = new FakeMic(); module.CreatePlayers = () => new FakePlayers(); module.MakeRoom = () => { };
        int copies = 0; module.CopyInstead = _ => { copies++; return Task.FromResult(true); };
        module.CreateDownload = (_, post) => new ModelDownload(Small, post);
        Directory.CreateDirectory(ModelStore.Folder); File.WriteAllBytes(ModelStore.OwnPath(Small), SmallFile);
        var live = SettingsService.Instance;
        live.CurrentConfig.AnimationMode = AnimationMode.FollowWindows;
        live.DeveloperMode = true; live.UpdateDictation(d => { d.Enabled = true; d.Shortcut = "F24"; });
        module.Start(); var session = module.Session ?? throw new Exception("Dictation: the mod is on");
        // No engine here, so the states after it are entered directly.
        void Enter(DictationPhase phase, bool byItself = false, bool faint = false)
        {
            typeof(DictationSession).GetProperty("CopiedByItself")!.SetValue(session, byItself);
            typeof(DictationSession).GetField("_tooFaint", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(session, faint);
            typeof(DictationSession).GetMethod("Enter", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(session, [phase]);
        }

        var host = new PodCardHost(module, () => false) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; host.Initialize();
        var shell = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(23), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = host };
        var stage = new Window { Content = new Grid { Background = Brushes.Gray, Children = { shell } }, Left = -9000, Top = 0, Width = 300, Height = 90, WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false };
        stage.Show();
        EventHandler tick = (_, _) => host.Tick(); CompositionTarget.Rendering += tick;
        var sheet = new StackPanel { Background = Brushes.White, Width = 7 * 290 + 160 };
        WrapPanel row = null!;
        void Row(string name) => sheet.Children.Add(row = new WrapPanel { Children = { new TextBlock { Text = name, Width = 150, FontSize = 16, VerticalAlignment = VerticalAlignment.Center } } });
        void Snap()
        {
            stage.UpdateLayout(); var image = new RenderTargetBitmap(560, 120, 192, 192, PixelFormats.Pbgra32); var copy = new DrawingVisual();
            using (var c = copy.RenderOpen()) { c.DrawRectangle(Brushes.Gray, null, new Rect(0, 0, 280, 60)); var root = (FrameworkElement)stage.Content; c.DrawRectangle(new VisualBrush(shell) { Stretch = Stretch.None }, null, new Rect(140 - shell.ActualWidth / 2, 30 - shell.ActualHeight / 2, shell.ActualWidth, shell.ActualHeight)); }
            image.Render(copy); row.Children.Add(new Image { Source = image, Width = 280, Height = 60, Margin = new Thickness(5) });
        }
        // Milliseconds after the state began.
        void Film(string name, Action begin, params int[] at) { Row(name); begin(); var w = System.Diagnostics.Stopwatch.StartNew(); foreach (int ms in at) { if (ms > w.ElapsedMilliseconds) Pump(ms - w.ElapsedMilliseconds); Snap(); } }
        DictationCardView View() => (DictationCardView)host.ActiveView;
        void Leave() { session.Stop(); Pump(450); Check(host.Visibility != Visibility.Visible, "it leaves"); }
        double At() => host.Width;
        try
        {
            foreach (var look in new[] { DictationLook.BigMouth, DictationLook.Lines })
            {
                live.UpdateDictation(d => d.Look = look); session = module.Session!;
                Film($"{look}: hold", () => { session.Press(TimeSpan.Zero); Enter(DictationPhase.Listening); mic.Say(Sound(1, .3)); }, 100, 400);
                Check(At() == 100 && View() is { Message: null, Cancel.IsVisible: false }, "holding stays small"); session.Stop(); Pump(450);

                Film($"{look}: hands-free", () => { module.Talk(); mic.Say(Sound(1, .3)); }, 100, 300, 700);
                Check(At() == DictationCardView.HandsFreeWidth && View() is { Cancel.IsVisible: true, Finish.IsVisible: true, Message: null }, "hands-free makes room for Cancel and Finish");
                View().Cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Check(session.Phase == DictationPhase.Cancelled, "Cancel throws it away");
                Pump(400); Check(At() == 100 && !View().Cancel.IsVisible, "and the card is small again"); Leave();
                module.Talk(); Pump(600); View().Finish.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Check(session.Phase == DictationPhase.Working, "Finish works it out"); Leave();

                Film($"{look}: faint", () => { module.Talk(); mic.Say(Quiet(1)); mic.Say(Sound(8, .0018)); }, 300, 540, 700, 850, 1500, 3300);
                Check(View() is { Message: null, Cancel.IsVisible: true } && At() == DictationCardView.HandsFreeWidth && session.Phase == DictationPhase.Listening, "the mouth and its buttons come back"); Pump(1500); Check(View().Message == null, "it is said once"); Leave();

                foreach (var (name, begin, text, button) in new (string, Action, string, bool)[]
                {
                    ("no speech", () => Enter(DictationPhase.NoSound), "Say that again?", true),
                    ("mic blocked", () => { module.Talk(); mic.Fail(DictationProblem.MicrophoneBlocked); }, "Allow your mic", true),
                    ("no mic", () => { module.Talk(); mic.Fail(DictationProblem.NoMicrophone); }, "Plug in a mic", true),
                    ("failed", () => { module.Talk(); mic.Fail(DictationProblem.EngineFailed); }, "Let\u2019s try that again", true),
                    ("copied", () => Enter(DictationPhase.Copied, byItself: true), "Copied, paste anywhere", false),
                    ("held", () => Enter(DictationPhase.NotPasted), "Copy your text", true),
                    ("not sure", () => Enter(DictationPhase.NotPasted, faint: true), "Not sure I got that", true),
                })
                {
                    // The face, the words halfway through their wave, and everything at rest.
                    Film($"{look}: {name}", begin, 300, 640, 760, 900, 1050, 1250, 1850);
                    Check(View().Message?.Text == text && Math.Abs(At() - DictationCardView.WidthOf(View().Message!)) < .01 && View().Button.IsVisible == button, $"{name}: \"{View().Message?.Text}\", {At():F0} wide");
                    Check(host.Applied.HoldsPointerCriticalUi == button && !View().IsMoving, $"{name}: the pod holds still for a button, and nothing is drawn any more");
                    Check(!Below<MotionElement>(View()).Any(m => m.IsDrawing), $"{name}: the words and icons are at rest too");
                    Check(Below<MovingIcon>(View()).Count(i => i.IsVisible) == (button ? 2 : 1), $"{name}: its icon, and the button's");
                    var words = Below<MovingText>(View()).First(t => t.Text == text); var box = words.TransformToAncestor(host).TransformBounds(new Rect(words.RenderSize));
                    Check(box.Left >= 30 && box.Right <= host.Width - (button ? 36 : 12), $"{name}: the words fit ({box.Left:F0} to {box.Right:F0} of {host.Width:F0})");
                    if (name == "held")
                    {
                        typeof(DictationModule).GetField("_held", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(module, "words"); int before = copies;
                        View().Button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(30); Check(copies == before + 1 && View().Message?.Text == "Copied, paste anywhere", "Copy says so at once"); Snap(); Check(Below<MotionElement>(View()).Any(m => m.IsDrawing), "and its new words move"); Pump(450); Check(!View().Button.IsVisible, "without a button"); Snap();
                    }
                    Leave();
                }
            }

            live.CurrentConfig.AnimationMode = AnimationMode.Off; Enter(DictationPhase.NoSound); Pump(60);
            Check(View().Message?.Text == "Say that again?" && View().Opacity == 1 && Math.Abs(At() - DictationCardView.WidthOf(View().Message!)) < .01, "with animations off, the words are there at once"); Check(!Below<MotionElement>(View()).Any(m => m.IsDrawing), "without moving"); session.Stop(); Pump(100);
            Console.WriteLine("Dictation pill: every state, both looks, widths, buttons and copying passed; the picture is obj/dictation-pill.png.");
        }
        finally
        {
            CompositionTarget.Rendering -= tick;
            sheet.Measure(new Size(sheet.Width, double.PositiveInfinity)); sheet.Arrange(new Rect(sheet.DesiredSize)); sheet.UpdateLayout();
            if (sheet.ActualHeight > 0) Save(sheet, "obj/dictation-pill.png", 1);
            stage.Close(); module.Stop();
        }
    }
}
