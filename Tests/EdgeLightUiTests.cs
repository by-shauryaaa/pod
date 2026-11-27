using System;
using System.Linq;
using System.Windows;
using AgyPet.Config;
using AgyPet.State;

// --ui-edgelight: the real pod and edge light overlay (docs/edge-light-plan.md). The light follows a pretend
// camera, lingers briefly after it, the tray toggle overrides it, it steps aside for the pointer, and it never
// takes clicks. Uses the throwaway test config; --hold keeps it on screen longer to look at.
static partial class Program
{
    static void RunUiEdgeLightTest(string[] args)
    {
        var app = CreateTestApp();
        var settings = SettingsService.Instance;
        settings.UpdateEdgeLight(s => { s.Mode = EdgeLightMode.WithCamera; s.Brightness = 3; s.Warmth = 3; s.Width = 1; s.DodgePointer = false; });
        PetStateManager.Instance.ResetToReady();

        var window = CreateQuietPod();
        window.EdgeLightCameraOverride = false;
        double hold = args.Contains("--hold") ? 15 : 0;
        int phase = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        AgyPet.Views.EdgeLightOverlayWindow Overlay() => window.EdgeLightWindow ?? throw new Exception("no overlay window");
        timer.Tick += (_, _) =>
        {
            try
            {
                double t = clock.Elapsed.TotalSeconds;
                switch (phase)
                {
                    case 0 when t > 1.5:
                        Check(!window.IsEdgeLightShowing, "no light while the camera is off");
                        window.EdgeLightCameraOverride = true;
                        phase = 1; clock.Restart(); break;
                    case 1 when t > 1.8 + hold:
                        Check(window.IsEdgeLightShowing, "the camera turns the light on");
                        var overlay = Overlay();
                        Check(overlay.IsVisible, "the overlay is showing");
                        Check(Math.Abs(overlay.LightOpacity - overlay.TargetOpacity) < .02, $"faded in to Bright ({overlay.LightOpacity:0.00})");
                        Check(overlay.Layer.Band > 60, $"band is drawn ({overlay.Layer.Band})");
                        Check(overlay.IsClickThrough, "the overlay keeps WS_EX_LAYERED | WS_EX_TRANSPARENT");
                        var onBand = overlay.PointToScreen(new Point(overlay.ActualWidth * .3, overlay.Layer.Band * .4));
                        var hit = WindowFromPoint(new POINT { X = (int)onBand.X, Y = (int)onBand.Y });
                        Check(hit != overlay.Handle && GetAncestor(hit, 2) != overlay.Handle, "the light doesn't take the pointer");
                        Check(Application.Current.Windows.OfType<AgyPet.Views.EdgeLightOverlayWindow>().Count() == 1, "one overlay");

                        // Pointer dodge, driven directly so the test doesn't move the real pointer.
                        overlay.UpdatePointer(onBand, dodge: true, dt: 1, animate: true);
                        Check(overlay.Dodge == 1 && overlay.Layer.OpacityMask != null, "the light fades under the pointer");
                        var middle = overlay.PointToScreen(new Point(overlay.ActualWidth / 2, overlay.ActualHeight / 2));
                        overlay.UpdatePointer(middle, dodge: true, dt: 1, animate: true);
                        Check(overlay.Dodge == 0 && overlay.Layer.OpacityMask == null, "and comes back when the pointer leaves");
                        Console.WriteLine($"Edge light live: band {overlay.Layer.Band}, colour {overlay.Layer.LightColor}, opacity {overlay.LightOpacity:0.00}.");

                        window.EdgeLightCameraOverride = false;
                        phase = 2; clock.Restart(); break;
                    case 2 when t > 1.5:
                        Check(window.IsEdgeLightShowing, "the light lingers a moment after the camera stops");
                        phase = 3; clock.Restart(); break;
                    case 3 when t > 3:
                        Check(!window.IsEdgeLightShowing, "then goes off");
                        window.ToggleEdgeLight();
                        Check(window.IsEdgeLightShowing, "the tray toggle turns it on without the camera");
                        window.ToggleEdgeLight();
                        Check(!window.IsEdgeLightShowing, "and off again");
                        settings.UpdateEdgeLight(s => { s.Mode = EdgeLightMode.Always; s.Warmth = 0; s.Brightness = 0; });
                        phase = 4; clock.Restart(); break;
                    case 4 when t > 1:
                        Check(window.IsEdgeLightShowing, "Always turns it on");
                        Check(Overlay().Layer.LightColor == EdgeLightSettings.KelvinToColor(2700), "Candle warmth applies");
                        Check(Math.Abs(Overlay().LightOpacity - .45) < .03, $"Dim brightness applies ({Overlay().LightOpacity:0.00})");
                        settings.UpdateEdgeLight(s => s.Mode = EdgeLightMode.Off);
                        phase = 5; clock.Restart(); break;
                    case 5 when t > 1:
                        Check(!window.IsEdgeLightShowing && !Overlay().IsVisible, "Off fades it out and hides the overlay");
                        window.PreviewEdgeLight(TimeSpan.FromSeconds(1));
                        Check(window.IsEdgeLightShowing, "preview shows it while Off");
                        phase = 6; clock.Restart(); break;
                    case 6 when t > 2.6:
                        Check(!window.IsEdgeLightShowing, "the preview ends by itself");
                        Console.WriteLine("--ui-edgelight passed.");
                        timer.Stop(); window.Close(); app.Shutdown(); break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAILED: " + ex.Message);
                timer.Stop(); window.Close(); app.Shutdown(1);
            }
        };
        timer.Start();
        window.Show();
        app.Run();
    }
}
