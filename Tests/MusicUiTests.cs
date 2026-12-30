using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Music;
using AgyPet.State;
using MediaTimeline = AgyPet.Modules.Music.MediaTimeline;

static partial class Program
{
    // Drives the real pod window through the Music card's normal states and saves previews to obj/music-*.png.
    static void RunUiMusicTest()
    {
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        var fake = new FakeMediaSource { CurrentSessionId = "s1" };
        var module = (MusicModule)ModuleRegistry.Get(MusicModule.ModuleId)!;
        AgyPet.Native.OutputVolume? volume = null;
        const string device = "Headphones (Qualcomm(R) Aqstic(TM) Audio)";
        module.UseServices(new MusicServices { UseSystemEvents = false, CreateSource = _ => Task.FromResult<IMediaSource?>(fake),
            Activate = (_, _) => { }, ResolveAudioApp = (_, _) => (_, _) => true,
            ReadAudio = _ => new AgyPet.Native.AppAudio(volume, volume == null ? null : device, volume == null ? null : "buds", Active: true), ResolveAppName = MusicModule.AppName,
            ListOutputs = () => [new("speakers", "Speakers", OutputKind.Speaker), new("buds", "Galaxy Buds", OutputKind.Headphones)], SwitchOutput = _ => false, SetDeviceVolume = (_, _, _) => false });
        SettingsService.Instance.UpdateMusic(m => { m.Enabled = true; m.UseArtColours = true; m.ShowTransition = false; m.IgnoredApps = new(); });
        SettingsService.Instance.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        var shell = (Border)window.FindName("ShellBorder"); var card = window.GetCard(MusicModule.ModuleId)!;

        var heart = MusicTests.Png(300, 300, Color.FromRgb(120, 200, 230), Color.FromRgb(240, 90, 150));
        var video = MusicTests.Png(640, 360, Color.FromRgb(30, 40, 60), Color.FromRgb(250, 190, 40));
        var portrait = MusicTests.Png(300, 300, Color.FromRgb(70, 120, 200), Color.FromRgb(245, 235, 220));
        var nearEndColour = Colors.Transparent;
        MediaSessionSnapshot Session(string title, string artist, string album, MediaPlaybackState state = MediaPlaybackState.Playing,
            double position = 72, double duration = 220, byte[]? art = null, string id = "s1", string app = "Spotify.exe") =>
            new(id, app, MediaTrack.Create(title, artist, album), state, MediaKind.Music, 1.0,
                duration > 0 ? new MediaTimeline(TimeSpan.Zero, TimeSpan.FromSeconds(duration), TimeSpan.FromSeconds(position), DateTimeOffset.Now) : MediaTimeline.Unknown,
                new MediaControls(true, true, true, duration > 0), art == null ? null : MusicTests.Thumbnail(art));

        var steps = new MusicUiStep[]
        {
            new("playing", new[] { Session("Motorcycle Boy", "Fontaines D.C.", "Romance", art: heart) }, false, null, () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(view.Ring.Art != null && Math.Abs(view.Ring.ArcDegrees - 118) <= 2, $"art and a ~118° arc for 1:12 of 3:40 ({view.Ring.ArcDegrees})");
                Check(card.Applied.CardColor != MusicModule.DefaultSurface && ArtPalette.ContrastWithBlack(card.Applied.CardColor) >= 7, "tinted surface keeps 7:1 contrast");
                Check(view.Album == "Romance", "artist and album both fit");
            }),
            new("no-art", new[] { Session("Starburster", "Fontaines D.C.", "Romance") }, false, null, () =>
            {
                Check(((MusicCardView)card.ActiveView).Ring.Art == null && card.Applied.CardColor == MusicModule.DefaultSurface, "no art: glyph on the default blue");
            }),
            new("paused", new[] { Session("Motorcycle Boy", "Fontaines D.C.", "Romance", MediaPlaybackState.Paused, art: heart) }, false, null, () =>
            {
                Check(((MusicCardView)card.ActiveView).Ring.Paused, "paused ring");
            }),
            new("live", new[] { Session("PSG vs Barcelona LIVE MATCH REACTION", "Markaroni", "", duration: 0, art: video) }, false, null, () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(view.Ring.ArcDegrees == -1 && view.Ring.Art?.PixelWidth > view.Ring.Art?.PixelHeight, "unknown duration: no arc; video art keeps 16:9 (the ring crops it)");
            }),
            new("long-text", new[] { Session("Ishq Wala Love | 4K | Alia Bhatt, Sidharth Malhotra, Varun Dhawan | Neeti Mohan | Salim Merchant",
                "Sony Music India Official Channel", "Student of the Year (Original Motion Picture Soundtrack)", art: heart) }, false, null, () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(view.ArtistWidth <= MusicCardView.TextWidth && view.Album == "", "a long artist hides the album and trims within 150 DIP");
            }),
            new("near-end", new[] { Session("Motorcycle Boy", "Fontaines D.C.", "Romance", position: 214, art: heart) }, false, null, () =>
            {
                Check(((MusicCardView)card.ActiveView).Ring.ArcDegrees >= 349, "near the end the arc is almost closed");
            }),
            // A real song change with the transition on: 250 ms settle, art decode, then the split for 1.3 s.
            new("next", new[] { Session("In the Modern World", "Fontaines D.C.", "Romance", position: 0, art: portrait) }, false, null, () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(module.State.Form == NowPlayingForm.Next && view.ShowsSplit && view.Title == "Motorcycle Boy", "split shows the outgoing song");
                Check(card.Width == 200 && card.Applied.CardColor == nearEndColour, "the split happens inside the 200 DIP card, in the old colour");
                Check(view.NextArt != null && view.TextColumnWidth == MusicCardView.SplitTextWidth, "next art in the circle, text narrowed to 107");
            }, () => { nearEndColour = card.Applied.CardColor; SettingsService.Instance.UpdateMusic(m => m.ShowTransition = true); }),
            new("swapped", new[] { Session("In the Modern World", "Fontaines D.C.", "Romance", position: 0, art: portrait) }, false, null, () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(module.State.Form == NowPlayingForm.Playing && view.Title == "In the Modern World" && !view.ShowsSplit, $"swapped to the new song ({module.State.Form}, {view.Title}, split {view.ShowsSplit}, swaps {module.Swaps})");
                Check(view.SlidesStarted == 1 && view.SlideOffset == 0 && module.Swaps == 1, "the art slid in once and settled in the ring");
                Check(card.Applied.CardColor == module.SurfaceFor(module.State.TrackKey) && card.Applied.CardColor != nearEndColour, "the card took the new song's colour");
            }, Wait: 1.8),
            new("expanded-64", new[] { Session("Motorcycle Boy", "Fontaines D.C.", "Romance", art: heart) }, true, new(64, false), () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(card.Width == 200 && Math.Abs(card.Height - 376) <= 1, $"expanded L with one app measures 200 × 376 ({card.Width}×{card.Height})");
                Check(view.Volume.PercentText == "64%" && view.Volume.Kind == OutputKind.Headphones, "volume pill: 64%, on headphones");
                Check(view.ShowsOutputs && view.Outputs.Selected == 1, "output row: the headphones");
                Check(Math.Abs(view.Transport.ActualWidth - 184) <= 1 && Math.Abs(view.Transport.ActualHeight - 36) <= 1, "transport row 184 × 36");
                Check(Math.Abs(view.PlayPauseButton.ActualWidth - 96) <= 1 && Math.Abs(view.PlayPauseButton.ActualHeight - 36) <= 1, $"play pill 96 × 36 ({view.PlayPauseButton.ActualWidth})");
                Check(Math.Abs(view.PreviousButton.ActualWidth - 20) <= 1 && Math.Abs(view.NextButton.ActualWidth - 20) <= 1, "previous/next 20 wide");
                var transportAt = view.Transport.TranslatePoint(new Point(0, 0), card);
                Check(Math.Abs(transportAt.X - 8) < .5 && Math.Abs(transportAt.Y - 8) < .5, $"transport first, at (8, 8) ({transportAt})");
                Check(Math.Abs(view.Seek.ActualWidth - 184) <= 1 && Math.Abs(view.Seek.ActualHeight - 16) <= 1 && view.Seek.Left.StartsWith("-2:"), "player bar 184 × 16 with the time left");
                Check(Math.Abs(view.ArtistRow.ActualHeight - 13) <= 1 && Math.Abs(view.AlbumRow.ActualHeight - 13) <= 1, "rows 13 high");
                Check(new FrameworkElement[] { view.Volume, view.Outputs }.All(p => p.ActualWidth == 184 && p.ActualHeight == 20), "pills 184 × 20");
                var artAt = view.ArtButton.TranslatePoint(new Point(0, 0), card);
                Check(Math.Abs(view.ArtButton.ActualWidth - 184) <= 1 && Math.Abs(view.ArtButton.ActualHeight - 184) <= 1 && Math.Abs(artAt.Y + 184 + 8 - card.Height) <= 1,
                    $"square art 184 × 184, last ({view.ArtButton.ActualWidth}×{view.ArtButton.ActualHeight} at {artAt})");
                Check(!view.ShowsSourcePill, "no app pill with one app");
            }, () => SettingsService.Instance.UpdateMusic(m => m.ShowTransition = false)),
            new("expanded-36", new[] { Session("Motorcycle Boy", "Fontaines D.C.", "Romance", art: heart) }, true, new(36, false), () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(view.Volume.PercentText == "36%", "36%");
            }),
            new("expanded-muted", new[] { Session("Motorcycle Boy", "Fontaines D.C.", "Romance", art: heart) }, true, new(64, true), () =>
            {
                Check(((MusicCardView)card.ActiveView).Volume.IsMuted, "muted");
            }),
            new("expanded-no-volume", new[] { Session("PSG vs Barcelona LIVE MATCH REACTION", "Markaroni", "", duration: 0, art: video) }, true, null, () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(!view.Seek.ShowsTimes && !view.Volume.IsVisible && !view.ShowsOutputs && Math.Abs(view.ArtButton.ActualHeight - 104) <= 1 && Math.Abs(card.Height - 225) <= 1,
                    $"live video: no times, no album, no volume, 16:9 art 184 × 104, height 225 ({card.Height}, art {view.ArtButton.ActualHeight})");
            }),
            new("two-apps", new[] { Session("Motorcycle Boy", "Fontaines D.C.", "Romance", art: heart),
                Session("PSG vs Barcelona LIVE MATCH REACTION", "Markaroni", "", duration: 0, art: video, id: "s2", app: "Brave") }, false, null, () =>
            {
                Check(((MusicCardView)card.ActiveView).Ring.Badge == 2, "badge shows two apps");
            }),
            new("two-apps-expanded", new[] { Session("Motorcycle Boy", "Fontaines D.C.", "Romance", art: heart),
                Session("PSG vs Barcelona LIVE MATCH REACTION", "Markaroni", "", duration: 0, art: video, id: "s2", app: "Brave") }, true, new(64, false), () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(view.ShowsApps && view.Apps.Selected == 0 && Math.Abs(card.Height - 402) <= 1, $"with the app row the card is 200 × 402 ({card.Height})");
            }),
        };
        // Every Settings → Demo state, over the same live sessions (the demo overrides what the card shows).
        var liveSessions = steps[^1].Sessions;
        steps = steps.Concat(Enum.GetValues<MusicDemoKind>().Select(kind => new MusicUiStep("demo-" + kind.ToString().ToLowerInvariant(), liveSessions,
            kind.ToString().StartsWith("Expanded"), null, () =>
            {
                var view = (MusicCardView)card.ActiveView;
                Check(module.IsDemo, $"{kind}: demo active");
                if (kind == MusicDemoKind.Next) Check(view.ShowsSplit && view.NextArt != null, "Next demo: split with next art");
                if (kind == MusicDemoKind.Transition) Check(module.State.Track.Title == "In the Modern World" && module.Swaps == 2 && view.SlideOffset == 0, "Transition demo: swapped and slid");
                if (kind == MusicDemoKind.ExpandedMuted) Check(view.Volume.IsMuted && view.Volume.FillShare == 0, "muted demo");
                if (kind == MusicDemoKind.ExpandedBoost) Check(view.Volume.ShownLevel == 2 && view.Volume.Words == "Medium boost" && view.Volume.ShowsBolt, "boost demo");
                if (kind == MusicDemoKind.ExpandedScrobbled) Check(view.Mark.Words == "Scrobbled", "scrobbled demo");
                if (kind == MusicDemoKind.ExpandedTwoSources) Check(view.ShowsApps && view.ShowsOutputs, "two-source demo shows the apps and the outputs");
                if (kind == MusicDemoKind.NoArt) Check(view.Ring.Art == null && card.Applied.CardColor == MusicModule.DefaultSurface, "no-art demo");
            }, () => module.ShowDemo(kind), kind == MusicDemoKind.Transition ? 3.2 : 0.8))).ToArray();

        void Save(string name)
        {
            window.UpdateLayout();
            // Rendered at 3x (288 DPI) so the ring and type can be reviewed against the Figma frames.
            const int scale = 3;
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.Width) * scale, (int)Math.Ceiling(window.Height) * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, window.Width, window.Height));
            bitmap.Render(backdrop); bitmap.Render(window);
            double left = Math.Max(0, Canvas.GetLeft(shell) - 12);
            var crop = new Int32Rect((int)left * scale, 0, (int)Math.Min(window.Width - left, shell.Width + 24) * scale, (int)Math.Min(window.Height, card.Height + 28) * scale);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.CroppedBitmap(bitmap, crop)));
            using var output = File.Create("obj/music-" + name + ".png"); encoder.Save(output);
        }

        int index = -1, stage = 0;
        bool savedMidSlide = false;
        PodLauncherView Drawer() => (PodLauncherView)typeof(AgyPet.MainWindow).GetField("_launcherView",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 8) { Console.Error.WriteLine($"Stuck at step {index}"); timer.Stop(); window.Close(); return; }
            // One frame from the middle of the slide, for review.
            if (!savedMidSlide && module.Swaps == 1 && Descendants<MusicCardView>(card).Any(v => v.Opacity > 0.5 && v.SlideOffset is > 20 and < 140))
            { savedMidSlide = true; Save("swap-mid-slide"); }
            // Long enough for the art to decode and the colour morph to finish.
            if (clock.Elapsed.TotalSeconds < (index >= 0 && index < steps.Length ? steps[index].Wait : .8) || window.IsAnimating) return;
            // A new title takes most of a second to settle.
            if (index >= 0 && index < steps.Length && !steps[index].Name.Contains("scrobbled") && clock.Elapsed.TotalSeconds < steps[index].Wait + 1 && Descendants<MotionElement>(card).Any(m => m.IsDrawing)) return;
            if (index == steps.Length) { NextStage(); return; }
            if (index >= 0)
            {
                var step = steps[index];
                Check(card.Applied.Visibility == (step.Hover ? CardVisibility.Expanded : CardVisibility.Normal), $"{step.Name}: visibility");
                if (!step.Hover)
                {
                    var antigravity = window.GetCard(AgyPet.Modules.AntigravityModule.ModuleId);
                    Check(card.Width == 200 && card.Height == 40 && shell.Width == 249, $"{step.Name}: L card beside Antigravity Mini ({card.Width}×{card.Height}, shell {shell.Width}, antigravity {antigravity?.Width} {antigravity?.Visibility}, t {clock.Elapsed.TotalSeconds:0.0})");
                    var ring = ((MusicCardView)card.ActiveView).Ring;
                    var origin = ring.TranslatePoint(new Point(0, 0), card);
                    Check(Math.Abs(origin.X - 4) < .5 && Math.Abs(origin.Y - 4) < .5 && ring.ActualWidth == 32, $"{step.Name}: art ring at (4, 4), 32 DIP ({origin})");
                }
                step.Verify();
                Check(!Descendants<MotionElement>(card).Any(m => m.IsDrawing) || step.Name.Contains("scrobbled"), $"{step.Name}: a card at rest asks for no frames");
                Save(step.Name);
                if (step.Hover) module.SetHovered(false);
            }
            index++;
            if (index == steps.Length) { NextStage(); return; }
            steps[index].Before?.Invoke();
            volume = steps[index].Volume;
            fake.Sessions = steps[index].Sessions; fake.Raise();
            if (steps[index].Hover) module.SetHovered(true);
            clock.Restart();
        };
        // After the steps: the drawer and the Settings page, one stage per tick.
        void NextStage()
        {
            if (stage++ == 0)
            {
                module.StopDemo();
                window.OpenModuleDrawer();
                ((DispatcherTimer)typeof(AgyPet.MainWindow).GetField("_launcherPointerTimer", System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!).Stop();
                clock.Restart(); return;
            }
            if (stage == 2)
            {
                var mini = module.Minis[0];
                var miniView = new MiniView(mini);
                module.ShowDemo(MusicDemoKind.MiniResume);
                miniView.Apply(mini.MiniPresentation);
                miniView.Measure(new Size(200, 32));
                miniView.Arrange(new Rect(0, 0, Math.Max(miniView.DesiredSize.Width, 100), 32));
                miniView.UpdateLayout();
                SaveVisual(miniView, "obj/music-mini-resume.png");

                module.ShowDemo(MusicDemoKind.MiniOpenApp);
                miniView.Apply(mini.MiniPresentation);
                miniView.Measure(new Size(200, 32));
                miniView.Arrange(new Rect(0, 0, Math.Max(miniView.DesiredSize.Width, 100), 32));
                miniView.UpdateLayout();
                SaveVisual(miniView, "obj/music-mini-openapp.png");
                module.StopDemo();

                window.SelectDrawerModule(MusicModule.ModuleId);
                clock.Restart();
                return;
            }
            var music = Drawer().OpenCircle!;
            bool live = module.Presentation.Visibility != CardVisibility.Hidden;
            Check(music.ShowsCard == live && (!live || music.OpenView is MusicCardView), "Music opens its own card while there is a song to show");
            Check(music.Width == 200 && (!live || music.Height > 200), $"at the card's own size ({music.Width} × {music.Height})");
            window.CloseModuleDrawer();
            var settings = new AgyPet.Views.PodSettings.PodSettingsWindow { Width = 1000, Height = 1100 };
            settings.NavigateTo("music"); settings.Show(); settings.UpdateLayout();
            var texts = Descendants<TextBlock>(settings).Select(t => t.Text).ToList();
            Check(texts.Contains("Spotify") && texts.Contains("Brave"), "Settings page lists the apps seen");
            SaveVisual(settings, "obj/music-settings.png");
            settings.Close();
            timer.Stop(); window.Close();
        }

        void SaveVisual(FrameworkElement visual, string path)
        {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)visual.ActualWidth, (int)visual.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var output = File.Create(path); encoder.Save(output);
        }
        window.Loaded += (_, _) => { module.Start(); timer.Start(); };
        app.Run(window);
        module.Stop();
        Check(index == steps.Length, $"Music UI sequence finished ({index})");
        Check(savedMidSlide, "a mid-slide frame was captured");
        Check(stage == 3, $"drawer and Settings checks ran ({stage})");
        Console.WriteLine("Music UI: L geometry beside Antigravity, art ring position and arc, album tint and contrast, no-art, paused, live, long text, song-change split and slide, expanded controls, volume, two-app states, every demo state, the drawer and the Settings page passed.");
    }
}

// Wait: seconds after the step's change before checking (art decode and morphs; the swap needs the split to finish).
sealed record MusicUiStep(string Name, MediaSessionSnapshot[] Sessions, bool Hover, AgyPet.Native.OutputVolume? Volume, Action Verify, Action? Before = null, double Wait = 0.8);
