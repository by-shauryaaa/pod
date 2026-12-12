using System;
using System.Runtime.InteropServices;
using System.Windows;
using AgyPet.Controls.Festive;
using AgyPet.Controls.Snow;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AgyPet.Views;

// Click-through DirectComposition + Direct2D snow overlay over the pod display's work area (docs/performance-plan-v2.md).
// Uses WS_EX_NOREDIRECTIONBITMAP so frames stay on the GPU (no CPU readback) alongside WS_EX_LAYERED | WS_EX_TRANSPARENT
// so Windows passes mouse input through to normal and elevated windows underneath.
public sealed unsafe class SnowOverlayWindow : IDisposable
{
    private const uint WS_EX_TRANSPARENT = 0x20;
    private const uint WS_EX_TOOLWINDOW = 0x80;
    private const uint WS_EX_TOPMOST = 0x08;
    private const uint WS_EX_NOACTIVATE = 0x08000000;
    private const uint WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    private const uint WS_EX_LAYERED = 0x80000;
    private const long ClickThroughStyles = WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
    private const int GWL_EXSTYLE = -20;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int WM_DPICHANGED = 0x02E0;
    private const int D2DERR_RECREATE_TARGET = unchecked((int)0x8899000C);
    private const int DXGI_ERROR_DEVICE_REMOVED = unchecked((int)0x887A0005);
    private const int DXGI_ERROR_DEVICE_RESET = unchecked((int)0x887A0007);
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    private HWND _hwnd;
    private readonly WNDPROC _wndProcDelegate;
    private readonly string _className;
    private bool _disposed;
    private int _pxLeft, _pxTop, _pxWidth, _pxHeight;
    private double _dpiScale = 1.0;

    private ID3D11Device? _d3dDevice;
    private IDXGIDevice? _dxgiDevice;
    private IDXGIFactory2? _dxgiFactory;
    private IDXGISwapChain1? _swapChain;
    private IDCompositionDevice? _dcompDevice;
    private IDCompositionTarget? _dcompTarget;
    private IDCompositionVisual? _dcompVisual;
    private ID2D1Factory1? _d2dFactory;
    private ID2D1Device? _d2dDevice;
    private ID2D1DeviceContext? _d2dCtx;
    private ID2D1Bitmap1? _targetBitmap;

    private ID2D1SolidColorBrush? _flakeBrush;
    private ID2D1SolidColorBrush? _grainBrush;
    private ID2D1SolidColorBrush? _edgeBrush;
    private ID2D1SolidColorBrush? _crystalBrush;
    private ID2D1SolidColorBrush? _dropBrush;
    private ID2D1SolidColorBrush? _iceShineBrush;
    private ID2D1SolidColorBrush? _glintBrush;
    private ID2D1StrokeStyle? _roundStroke;
    private ID2D1GradientStopCollection? _snowStops;
    private ID2D1GradientStopCollection? _iceStops;
    private ID2D1LinearGradientBrush? _pileBrush;
    private double _pileBrushTop = double.NaN;
    private ID2D1LinearGradientBrush? _groundBrush;
    private double _groundBrushHeight = double.NaN;
    private ID2D1LinearGradientBrush? _iceBrush;
    private ID2D1SolidColorBrush? _spiceDustBrush;
    private ID2D1SolidColorBrush? _spiceGoldBrush;
    private ID2D1SolidColorBrush? _spiceBlueBrush;
    private ID2D1GradientStopCollection? _spiceHazeStops;
    private ID2D1LinearGradientBrush? _spiceHazeBrush;
    private double _spiceHazeHeight = double.NaN;

    public SnowSimulation? Simulation { get; set; }
    public SpiceStormModel? SpiceStorm { get; set; }
    public bool Crystals { get; set; }
    public double Opacity { get; set; } = 1.0;
    public bool IsVisible { get; private set; }
    // Set once drawing can't continue (no usable GPU or DirectComposition): the owner should turn snow off.
    public bool Failed { get; private set; }
    public Exception? FailureReason { get; private set; }
    private int _recreateFailures;
    private const int MaxRecreateFailures = 3;
    public IntPtr Handle => _hwnd.Value;
    public event EventHandler? Closed;

    public bool IsClickThrough => _hwnd != HWND.Null
        && (GetWindowLongPtr(_hwnd.Value, GWL_EXSTYLE).ToInt64() & (WS_EX_TRANSPARENT | WS_EX_LAYERED)) == (WS_EX_TRANSPARENT | WS_EX_LAYERED);

    public SnowOverlayWindow()
    {
        _wndProcDelegate = WndProc;
        _className = "AgPodDCompSnow_" + Guid.NewGuid().ToString("N");
        var hInst = PInvoke.GetModuleHandle((string?)null);
        fixed (char* pCls = _className)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = _wndProcDelegate,
                hInstance = new HINSTANCE(hInst.DangerousGetHandle()),
                lpszClassName = pCls
            };
            PInvoke.RegisterClassEx(wc);
        }

        uint exStyle = WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
        _hwnd = PInvoke.CreateWindowEx(
            (WINDOW_EX_STYLE)exStyle,
            _className,
            "agPod snow",
            WINDOW_STYLE.WS_POPUP,
            0, 0, 100, 100,
            HWND.Null,
            null,
            hInst,
            null);

        if (_hwnd == HWND.Null) throw new InvalidOperationException("Couldn't create the snow window.");
        try { InitGraphics(); }
        catch
        {
            Dispose();
            throw;
        }
    }

    private LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == WM_DISPLAYCHANGE || msg == WM_DPICHANGED)
        {
            _pxWidth = 0; // Force swapchain/DPI refresh on next Place.
        }
        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void InitGraphics()
    {
        // Try hardware GPU first; fall back to WARP software adapter if unavailable.
        int hr = D3D11CreateDevice(
            IntPtr.Zero, 1 /* HARDWARE */, IntPtr.Zero,
            (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            IntPtr.Zero, 0, 7u, out _d3dDevice, IntPtr.Zero, out _);
        if (hr < 0)
        {
            hr = D3D11CreateDevice(
                IntPtr.Zero, 5 /* WARP */, IntPtr.Zero,
                (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                IntPtr.Zero, 0, 7u, out _d3dDevice, IntPtr.Zero, out _);
            Marshal.ThrowExceptionForHR(hr);
        }

        _dxgiDevice = (IDXGIDevice)_d3dDevice!;
        _dxgiDevice.GetAdapter(out var adapter);
        adapter.GetParent(typeof(IDXGIFactory2).GUID, out object pFactory);
        Marshal.FinalReleaseComObject(adapter);
        _dxgiFactory = (IDXGIFactory2)pFactory;

        PInvoke.D2D1CreateFactory(
            D2D1_FACTORY_TYPE.D2D1_FACTORY_TYPE_SINGLE_THREADED,
            typeof(ID2D1Factory1).GUID,
            (D2D1_FACTORY_OPTIONS?)null,
            out object pD2dFactory).ThrowOnFailure();
        _d2dFactory = (ID2D1Factory1)pD2dFactory;

        _d2dFactory.CreateDevice(_dxgiDevice, out _d2dDevice);
        _d2dDevice!.CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS.D2D1_DEVICE_CONTEXT_OPTIONS_NONE, out _d2dCtx);

        _flakeBrush = Solid(235, 255, 255, 255);
        _grainBrush = Solid(255, 255, 255, 255);
        _edgeBrush = Solid(70, 60, 80, 120);
        _crystalBrush = Solid(240, 255, 255, 255);
        _dropBrush = Solid(215, 205, 228, 250);
        _iceShineBrush = Solid(200, 255, 255, 255);
        _glintBrush = Solid(255, 255, 255, 255);
        _spiceDustBrush = Solid(255, 232, 176, 102);
        _spiceGoldBrush = Solid(255, 255, 212, 118);
        _spiceBlueBrush = Solid(255, 76, 176, 255);

        var spiceHazeStops = stackalloc D2D1_GRADIENT_STOP[3];
        spiceHazeStops[0] = new D2D1_GRADIENT_STOP { position = 0f, color = Col(0, 212, 148, 66) };
        spiceHazeStops[1] = new D2D1_GRADIENT_STOP { position = 0.6f, color = Col(4, 218, 144, 58) };
        spiceHazeStops[2] = new D2D1_GRADIENT_STOP { position = 1.0f, color = Col(10, 224, 146, 56) };
        _d2dCtx!.CreateGradientStopCollection(spiceHazeStops, 3, D2D1_GAMMA.D2D1_GAMMA_2_2, D2D1_EXTEND_MODE.D2D1_EXTEND_MODE_CLAMP, out _spiceHazeStops);

        var strokeProps = new D2D1_STROKE_STYLE_PROPERTIES
        {
            startCap = D2D1_CAP_STYLE.D2D1_CAP_STYLE_ROUND,
            endCap = D2D1_CAP_STYLE.D2D1_CAP_STYLE_ROUND,
            dashCap = D2D1_CAP_STYLE.D2D1_CAP_STYLE_ROUND,
            lineJoin = D2D1_LINE_JOIN.D2D1_LINE_JOIN_ROUND
        };
        _d2dFactory.CreateStrokeStyle(&strokeProps, null, 0, out _roundStroke);

        var snowStops = stackalloc D2D1_GRADIENT_STOP[3];
        snowStops[0] = new D2D1_GRADIENT_STOP { position = 0f, color = Col(255, 255, 255, 255) };
        snowStops[1] = new D2D1_GRADIENT_STOP { position = 0.7f, color = Col(255, 0xF1, 0xF5, 0xFB) };
        snowStops[2] = new D2D1_GRADIENT_STOP { position = 1.0f, color = Col(255, 0xCB, 0xD8, 0xEC) };
        _d2dCtx!.CreateGradientStopCollection(snowStops, 3, D2D1_GAMMA.D2D1_GAMMA_2_2, D2D1_EXTEND_MODE.D2D1_EXTEND_MODE_CLAMP, out _snowStops);

        var iceStops = stackalloc D2D1_GRADIENT_STOP[3];
        iceStops[0] = new D2D1_GRADIENT_STOP { position = 0f, color = Col(245, 244, 249, 255) };
        iceStops[1] = new D2D1_GRADIENT_STOP { position = 0.55f, color = Col(205, 190, 216, 244) };
        iceStops[2] = new D2D1_GRADIENT_STOP { position = 1.0f, color = Col(225, 236, 246, 255) };
        _d2dCtx.CreateGradientStopCollection(iceStops, 3, D2D1_GAMMA.D2D1_GAMMA_2_2, D2D1_EXTEND_MODE.D2D1_EXTEND_MODE_CLAMP, out _iceStops);

        _d2dCtx.CreateLinearGradientBrush(
            new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES { startPoint = default, endPoint = new D2D_POINT_2F { y = 10 } },
            null, _iceStops, out _iceBrush);

        PInvoke.DCompositionCreateDevice(_dxgiDevice, typeof(IDCompositionDevice).GUID, out object pDcomp).ThrowOnFailure();
        _dcompDevice = (IDCompositionDevice)pDcomp;
        _dcompDevice.CreateTargetForHwnd(_hwnd, true, out _dcompTarget);
        _dcompDevice.CreateVisual(out _dcompVisual);
        _dcompTarget!.SetRoot(_dcompVisual);
    }

    private ID2D1SolidColorBrush Solid(byte a, byte r, byte g, byte b)
    {
        _d2dCtx!.CreateSolidColorBrush(Col(a, r, g, b), null, out var brush);
        return brush;
    }

    private static D2D1_COLOR_F Col(byte a, byte r, byte g, byte b) =>
        new() { a = a / 255f, r = r / 255f, g = g / 255f, b = b / 255f };

    public void Place(Rect dipArea)
    {
        if (_disposed || _hwnd == HWND.Null) return;
        uint dpi = PInvoke.GetDpiForWindow(_hwnd);
        double scale = dpi > 0 ? dpi / 96.0 : 1.0;
        int x = (int)Math.Round(dipArea.Left * scale);
        int y = (int)Math.Round(dipArea.Top * scale);
        int w = Math.Max(1, (int)Math.Round(dipArea.Width * scale));
        int h = Math.Max(1, (int)Math.Round(dipArea.Height * scale));

        if (x != _pxLeft || y != _pxTop || w != _pxWidth || h != _pxHeight || Math.Abs(scale - _dpiScale) > 0.001)
        {
            bool sizeChanged = w != _pxWidth || h != _pxHeight || _swapChain == null;
            _pxLeft = x;
            _pxTop = y;
            _pxWidth = w;
            _pxHeight = h;
            _dpiScale = scale;

            PInvoke.SetWindowPos(_hwnd, HWND.Null, x, y, w, h,
                SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER);

            try
            {
                if (sizeChanged && _d2dCtx != null)
                {
                    ResizeSwapChain(w, h, scale);
                }
                else if (_d2dCtx != null)
                {
                    float fDpi = (float)(96.0 * scale);
                    _d2dCtx.SetDpi(fDpi, fDpi);
                }
            }
            catch (Exception ex)
            {
                // The next InvalidateVisual rebuilds everything, or gives up.
                FailureReason = ex;
                ReleaseGraphics();
            }
        }
    }

    private void ResizeSwapChain(int w, int h, double scale)
    {
        if (_targetBitmap != null)
        {
            _d2dCtx!.SetTarget(null);
            Marshal.FinalReleaseComObject(_targetBitmap);
            _targetBitmap = null;
        }

        if (_swapChain == null)
        {
            var desc = new DXGI_SWAP_CHAIN_DESC1
            {
                Width = (uint)w,
                Height = (uint)h,
                Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                BufferUsage = (DXGI_USAGE)0x00000020u,
                BufferCount = 2,
                Scaling = DXGI_SCALING.DXGI_SCALING_STRETCH,
                SwapEffect = DXGI_SWAP_EFFECT.DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
                AlphaMode = DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED
            };
            _dxgiFactory!.CreateSwapChainForComposition(_dxgiDevice, desc, null, out _swapChain);
            _dcompVisual!.SetContent(_swapChain);
            _dcompDevice!.Commit();
        }
        else
        {
            _swapChain.ResizeBuffers(2, (uint)w, (uint)h, DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, 0);
        }

        _swapChain.GetBuffer(0, typeof(IDXGISurface).GUID, out object pSurface);
        var surface = (IDXGISurface)pSurface;
        float fDpi = (float)(96.0 * scale);
        var bp = new D2D1_BITMAP_PROPERTIES1_unmanaged
        {
            pixelFormat = new D2D1_PIXEL_FORMAT { format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED },
            dpiX = fDpi,
            dpiY = fDpi,
            bitmapOptions = D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_TARGET | D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_CANNOT_DRAW,
            colorContext = null
        };
        _d2dCtx!.CreateBitmapFromDxgiSurface(surface, &bp, out _targetBitmap);
        Marshal.FinalReleaseComObject(surface);
        _d2dCtx.SetTarget(_targetBitmap);
        _d2dCtx.SetDpi(fDpi, fDpi);
    }

    public void Show()
    {
        if (_disposed || _hwnd == HWND.Null || IsVisible) return;
        EnsureClickThrough();
        PInvoke.ShowWindow(_hwnd, SHOW_WINDOW_CMD.SW_SHOWNA);
        IsVisible = true;
    }

    public void Hide()
    {
        if (_disposed || _hwnd == HWND.Null || !IsVisible) return;
        ClearFrame();
        PInvoke.ShowWindow(_hwnd, SHOW_WINDOW_CMD.SW_HIDE);
        IsVisible = false;
    }

    public void EnsureClickThrough()
    {
        if (_hwnd == HWND.Null || IsClickThrough) return;
        long ex = GetWindowLongPtr(_hwnd.Value, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(_hwnd.Value, GWL_EXSTYLE, new IntPtr(ex | ClickThroughStyles | WS_EX_NOREDIRECTIONBITMAP));
    }

    public void PlaceBelow(IntPtr pod)
    {
        if (_disposed || _hwnd == HWND.Null) return;
        EnsureClickThrough();
        PInvoke.SetWindowPos(_hwnd, new HWND(pod != IntPtr.Zero ? pod : HWND_TOPMOST), 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    public void ClearFrame()
    {
        if (_disposed || _d2dCtx == null || _swapChain == null) return;
        try
        {
            _d2dCtx.BeginDraw();
            _d2dCtx.Clear(default(D2D1_COLOR_F));
            _d2dCtx.EndDraw(null, null);
            _swapChain.Present(0, 0);
        }
        catch (Exception ex)
        {
            // Hiding anyway; drawing is rebuilt before the next frame.
            FailureReason = ex;
            ReleaseGraphics();
        }
    }

    public void InvalidateVisual()
    {
        if (_disposed || Failed || !IsVisible) return;
        if (_d2dCtx == null || _swapChain == null)
        {
            RecreateDeviceResources();
            if (_d2dCtx == null || _swapChain == null) return;
        }

        try
        {
            DrawSimulation();
            _recreateFailures = 0;
        }
        catch (COMException ex) when (ex.HResult is D2DERR_RECREATE_TARGET or DXGI_ERROR_DEVICE_REMOVED or DXGI_ERROR_DEVICE_RESET)
        {
            // The GPU was reset or removed (driver update, sleep): rebuild and draw on the next frame.
            FailureReason = ex;
            RecreateDeviceResources();
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    private void DrawSimulation()
    {
        var ctx = _d2dCtx!;
        ctx.BeginDraw();
        ctx.Clear(default(D2D1_COLOR_F));

        var sim = Simulation;
        var spice = SpiceStorm;
        double alpha = Math.Clamp(Opacity, 0.0, 1.0);
        if (((sim != null && sim.Width > 1) || (spice != null && !spice.IsGone)) && alpha > 0.001)
        {
            bool pushedLayer = false;
            float boundsW = sim != null && sim.Width > 1 ? sim.Width : spice!.Width;
            float boundsH = sim != null && sim.Height > 1 ? sim.Height : spice!.Height;
            if (alpha < 0.999)
            {
                var lp = new D2D1_LAYER_PARAMETERS
                {
                    contentBounds = new D2D_RECT_F { left = 0, top = 0, right = boundsW, bottom = boundsH },
                    geometricMask = null,
                    maskAntialiasMode = D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE,
                    maskTransform = Matrix3x2(System.Numerics.Matrix3x2.Identity),
                    opacity = (float)alpha,
                    opacityBrush = null,
                    layerOptions = D2D1_LAYER_OPTIONS.D2D1_LAYER_OPTIONS_NONE
                };
                ctx.PushLayer(in lp, null);
                pushedLayer = true;
            }

            if (sim != null && sim.Width > 1)
            {
                foreach (var s in sim.Shards) DrawIcicle(ctx, s.X, s.Y, s.Len, s.W, s.Angle);
                DrawGround(ctx, sim);
                DrawPile(ctx, sim);
                DrawIcicles(ctx, sim);

                foreach (var f in sim.Flakes)
                {
                    float r = (float)(f.Size / 2.0);
                    if (Crystals && f.Size > 2.6) { DrawCrystal(ctx, f); continue; }
                    ctx.FillEllipse(new D2D1_ELLIPSE { point = new D2D_POINT_2F { x = (float)f.X, y = (float)f.Y }, radiusX = r, radiusY = r }, _flakeBrush);
                }
                foreach (var g in sim.Grains)
                {
                    float r = (float)(g.Size / 2.0);
                    ctx.FillEllipse(new D2D1_ELLIPSE { point = new D2D_POINT_2F { x = (float)g.X, y = (float)g.Y }, radiusX = r, radiusY = r }, _grainBrush);
                }
                foreach (var gl in sim.Glints)
                {
                    double k = Math.Sin(Math.PI * gl.T / gl.Life);
                    if (k <= 0) continue;
                    float r = (float)(2.2 * k);
                    _glintBrush!.SetOpacity((float)k);
                    ctx.DrawLine(new D2D_POINT_2F { x = (float)gl.X - r, y = (float)gl.Y }, new D2D_POINT_2F { x = (float)gl.X + r, y = (float)gl.Y }, _glintBrush, 0.6f, _roundStroke);
                    ctx.DrawLine(new D2D_POINT_2F { x = (float)gl.X, y = (float)gl.Y - r }, new D2D_POINT_2F { x = (float)gl.X, y = (float)gl.Y + r }, _glintBrush, 0.6f, _roundStroke);
                }
            }

            if (spice != null && !spice.IsGone) DrawSpiceStorm(ctx, spice);

            if (pushedLayer) ctx.PopLayer();
        }

        ctx.EndDraw(null, null);
        _swapChain!.Present(0, 0);
    }

    private void DrawSpiceStorm(ID2D1DeviceContext ctx, SpiceStormModel spice)
    {
        float op = (float)Math.Clamp(spice.Opacity, 0, 1);
        if (op <= 0.001f) return;

        if (_spiceHazeBrush == null || _spiceHazeHeight != spice.Height)
        {
            _spiceHazeHeight = spice.Height;
            Release(ref _spiceHazeBrush);
            ctx.CreateLinearGradientBrush(
                new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES
                {
                    startPoint = new D2D_POINT_2F { x = 0, y = 0 },
                    endPoint = new D2D_POINT_2F { x = 0, y = spice.Height }
                },
                null, _spiceHazeStops, out _spiceHazeBrush);
        }
        _spiceHazeBrush!.SetOpacity(op);
        ctx.FillRectangle(new D2D_RECT_F { left = 0, top = 0, right = spice.Width, bottom = spice.Height }, _spiceHazeBrush);

        foreach (var s in spice.Streaks)
        {
            double slope = s.Near ? 0.14 : 0.11;
            _spiceDustBrush!.SetOpacity((float)(s.Alpha * op));
            ctx.DrawLine(
                new D2D_POINT_2F { x = (float)(s.X - s.Len), y = (float)(s.Y - s.Len * slope) },
                new D2D_POINT_2F { x = (float)s.X, y = (float)s.Y },
                _spiceDustBrush, s.Near ? 1.0f : 1.4f, _roundStroke);
        }

        foreach (var m in spice.Motes)
        {
            if (m.Glint < 0.15) continue;
            var brush = m.Sapphire ? _spiceBlueBrush! : _spiceGoldBrush!;
            brush.SetOpacity((float)(m.Glint * (m.Sapphire ? 0.80 : 0.68) * op));
            float r = (float)m.Size;
            ctx.FillEllipse(new D2D1_ELLIPSE { point = new D2D_POINT_2F { x = (float)m.X, y = (float)m.Y }, radiusX = r, radiusY = r }, brush);
        }
    }

    private void DrawCrystal(ID2D1DeviceContext ctx, SnowSimulation.Flake f)
    {
        double r = f.Size * 1.75;
        double turn = f.Phase + f.Y * .012 * (f.Drift < 0 ? -1 : 1);
        for (int k = 0; k < 6; k++)
        {
            double a = turn + k * Math.PI / 3;
            double cx = Math.Cos(a), sy = Math.Sin(a);
            var p0 = new D2D_POINT_2F { x = (float)f.X, y = (float)f.Y };
            var p1 = new D2D_POINT_2F { x = (float)(f.X + cx * r), y = (float)(f.Y + sy * r) };
            ctx.DrawLine(p0, p1, _crystalBrush, 0.85f, _roundStroke);

            float fx = (float)(f.X + cx * r * .58), fy = (float)(f.Y + sy * r * .58);
            var fork = new D2D_POINT_2F { x = fx, y = fy };
            ctx.DrawLine(fork, new D2D_POINT_2F { x = (float)(fx + Math.Cos(a - .8) * r * .34), y = (float)(fy + Math.Sin(a - .8) * r * .34) }, _crystalBrush, 0.85f, _roundStroke);
            ctx.DrawLine(fork, new D2D_POINT_2F { x = (float)(fx + Math.Cos(a + .8) * r * .34), y = (float)(fy + Math.Sin(a + .8) * r * .34) }, _crystalBrush, 0.85f, _roundStroke);
        }
    }

    private void DrawPile(ID2D1DeviceContext ctx, SnowSimulation sim)
    {
        if (sim.Support is not (int a, int b)) return;
        var h = sim.Pile;
        var fl = sim.Floor;
        bool any = false;
        for (int x = a; x < b; x++) if (h[x] > .05) { any = true; break; }
        if (!any) return;

        float H(int x) => h[Math.Clamp(x, a, b - 1)];
        double Smooth(int x) => (H(x - 2) + 2 * H(x - 1) + 3 * h[x] + 2 * H(x + 1) + H(x + 2)) / 9.0;

        if (_pileBrush == null || _pileBrushTop != sim.SurfaceTop)
        {
            _pileBrushTop = sim.SurfaceTop;
            Release(ref _pileBrush);
            ctx.CreateLinearGradientBrush(
                new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES
                {
                    startPoint = new D2D_POINT_2F { x = 0, y = (float)(sim.SurfaceTop - sim.Cap - 2) },
                    endPoint = new D2D_POINT_2F { x = 0, y = (float)(sim.SurfaceTop + 2) }
                },
                null, _snowStops, out _pileBrush);
        }

        ID2D1PathGeometry? geo = null;
        ID2D1GeometrySink? sink = null;
        try
        {
            _d2dFactory!.CreatePathGeometry(out ID2D1PathGeometry createdGeo);
            geo = createdGeo;
            geo.Open(out sink);
            sink.BeginFigure(new D2D_POINT_2F { x = a, y = fl[a] }, D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_FILLED);
            var pts = new D2D_POINT_2F[(b - a) * 2 + 1];
            int n = 0;
            for (int x = a; x < b; x++) pts[n++] = new D2D_POINT_2F { x = x + .5f, y = (float)(fl[x] - Smooth(x)) };
            pts[n++] = new D2D_POINT_2F { x = b, y = fl[b - 1] };
            for (int x = b - 1; x >= a; x--) pts[n++] = new D2D_POINT_2F { x = x + .5f, y = fl[x] };
            fixed (D2D_POINT_2F* pPts = pts) sink.AddLines(pPts, (uint)pts.Length);
            sink.EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_CLOSED);
            sink.Close();
            ctx.FillGeometry(geo, _pileBrush, null);
        }
        finally
        {
            Release(ref sink);
            Release(ref geo);
        }

        // Edge only where there's snow.
        ID2D1PathGeometry? edge = null;
        ID2D1GeometrySink? esink = null;
        try
        {
            _d2dFactory.CreatePathGeometry(out ID2D1PathGeometry createdEdge);
            edge = createdEdge;
            edge.Open(out esink);
            bool open = false;
            for (int x = a; x < b; x++)
            {
                double s = Smooth(x);
                var pt = new D2D_POINT_2F { x = x + .5f, y = (float)(fl[x] - s) };
                if (s > .3)
                {
                    if (!open) { esink.BeginFigure(pt, D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_HOLLOW); open = true; }
                    else esink.AddLine(pt);
                }
                else if (open)
                {
                    esink.EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_OPEN);
                    open = false;
                }
            }
            if (open) esink.EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_OPEN);
            esink.Close();
            ctx.DrawGeometry(edge, _edgeBrush, 0.75f, null);
        }
        finally
        {
            Release(ref esink);
            Release(ref edge);
        }
    }

    private void DrawIcicles(ID2D1DeviceContext ctx, SnowSimulation sim)
    {
        foreach (var i in sim.Icicles)
        {
            if (i.Len <= .3) continue;
            var (x, y) = sim.IcicleRoot(i);
            DrawIcicle(ctx, x, y, i.Len, i.W * Math.Clamp(i.Len / i.Max + .35, 0, 1), 0);
            if (i.Len > 4 && i.Drip < 1)
            {
                float r = (float)(1.2 * (1 - Math.Max(0, i.Drip)));
                ctx.FillEllipse(new D2D1_ELLIPSE { point = new D2D_POINT_2F { x = (float)x, y = (float)(y + i.Len + r * .4) }, radiusX = r, radiusY = r * 1.15f }, _dropBrush);
            }
        }
        foreach (var d in sim.Drops)
        {
            ctx.FillEllipse(new D2D1_ELLIPSE { point = new D2D_POINT_2F { x = (float)d.X, y = (float)d.Y }, radiusX = (float)(d.Size * .42), radiusY = (float)(d.Size * (d.Vy > 200 ? .8 : .45)) }, _dropBrush);
        }
    }

    private void DrawIcicle(ID2D1DeviceContext ctx, double x, double y, double len, double w, double angle)
    {
        const int steps = 7;
        double Half(double t) => w / 2 * Math.Pow(1 - t, 1.15) * (1 + .07 * Math.Sin(t * 13 + x)) + w * .45 * Math.Exp(-t * len / 1.1);

        ID2D1PathGeometry? geo = null;
        ID2D1GeometrySink? sink = null;
        try
        {
            _d2dFactory!.CreatePathGeometry(out ID2D1PathGeometry createdGeo);
            geo = createdGeo;
            geo.Open(out sink);
            sink.BeginFigure(new D2D_POINT_2F { x = (float)(x - Half(0)), y = (float)y }, D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_FILLED);
            for (int k = 1; k <= steps; k++)
                sink.AddLine(new D2D_POINT_2F { x = (float)(x - Half(k / (double)steps)), y = (float)(y + len * k / steps) });
            for (int k = steps; k >= 0; k--)
                sink.AddLine(new D2D_POINT_2F { x = (float)(x + Half(k / (double)steps)), y = (float)(y + len * k / steps) });
            sink.EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_CLOSED);
            sink.Close();

            if (angle != 0)
            {
                var mat = Matrix3x2(System.Numerics.Matrix3x2.CreateRotation((float)angle, new System.Numerics.Vector2((float)x, (float)(y + len))));
                ctx.SetTransform(&mat);
            }

            _iceBrush!.SetStartPoint(new D2D_POINT_2F { x = 0, y = (float)y });
            _iceBrush.SetEndPoint(new D2D_POINT_2F { x = 0, y = (float)(y + len) });
            ctx.FillGeometry(geo, _iceBrush, null);
            ctx.DrawGeometry(geo, _edgeBrush, 0.75f, null);
            if (len > 4)
            {
                ctx.DrawLine(
                    new D2D_POINT_2F { x = (float)(x - w * .16), y = (float)(y + len * .12) },
                    new D2D_POINT_2F { x = (float)(x - w * .07), y = (float)(y + len * .62) },
                    _iceShineBrush, 0.6f, _roundStroke);
            }
            if (angle != 0)
            {
                var id = Matrix3x2(System.Numerics.Matrix3x2.Identity);
                ctx.SetTransform(&id);
            }
        }
        finally
        {
            Release(ref sink);
            Release(ref geo);
        }
    }

    private void DrawGround(ID2D1DeviceContext ctx, SnowSimulation sim)
    {
        var g = sim.Ground;
        bool any = false;
        foreach (float v in g) if (v > .05) { any = true; break; }
        if (!any) return;

        double baseY = sim.Height, cell = SnowSimulation.GroundCell;
        static double GroundHeight(float[] arr, int i) => (arr[Math.Max(0, i - 1)] + 2 * arr[i] + arr[Math.Min(arr.Length - 1, i + 1)]) / 4.0;

        if (_groundBrush == null || _groundBrushHeight != baseY)
        {
            _groundBrushHeight = baseY;
            Release(ref _groundBrush);
            ctx.CreateLinearGradientBrush(
                new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES
                {
                    startPoint = new D2D_POINT_2F { x = 0, y = (float)(baseY - SnowSimulation.GroundMax) },
                    endPoint = new D2D_POINT_2F { x = 0, y = (float)baseY }
                },
                null, _snowStops, out _groundBrush);
        }

        ID2D1PathGeometry? geo = null;
        ID2D1GeometrySink? sink = null;
        try
        {
            _d2dFactory!.CreatePathGeometry(out ID2D1PathGeometry createdGeo);
            geo = createdGeo;
            geo.Open(out sink);
            sink.BeginFigure(new D2D_POINT_2F { x = 0, y = (float)baseY }, D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_FILLED);
            var pts = new D2D_POINT_2F[g.Length + 3];
            pts[0] = new D2D_POINT_2F { x = 0, y = (float)(baseY - GroundHeight(g, 0)) };
            for (int i = 0; i < g.Length; i++)
                pts[i + 1] = new D2D_POINT_2F { x = (float)(i * cell + cell / 2), y = (float)(baseY - GroundHeight(g, i)) };
            pts[g.Length + 1] = new D2D_POINT_2F { x = sim.Width, y = (float)(baseY - GroundHeight(g, g.Length - 1)) };
            pts[g.Length + 2] = new D2D_POINT_2F { x = sim.Width, y = (float)baseY };
            fixed (D2D_POINT_2F* pPts = pts) sink.AddLines(pPts, (uint)pts.Length);
            sink.EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_CLOSED);
            sink.Close();
            ctx.FillGeometry(geo, _groundBrush, null);
        }
        finally
        {
            Release(ref sink);
            Release(ref geo);
        }

        ID2D1PathGeometry? edge = null;
        ID2D1GeometrySink? esink = null;
        try
        {
            _d2dFactory.CreatePathGeometry(out ID2D1PathGeometry createdEdge);
            edge = createdEdge;
            edge.Open(out esink);
            bool open = false;
            for (int i = 0; i < g.Length; i++)
            {
                double s = GroundHeight(g, i);
                var pt = new D2D_POINT_2F { x = (float)(i * cell + cell / 2), y = (float)(baseY - s) };
                if (s > .4)
                {
                    if (!open) { esink.BeginFigure(pt, D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_HOLLOW); open = true; }
                    else esink.AddLine(pt);
                }
                else if (open)
                {
                    esink.EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_OPEN);
                    open = false;
                }
            }
            if (open) esink.EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_OPEN);
            esink.Close();
            ctx.DrawGeometry(edge, _edgeBrush, 0.75f, null);
        }
        finally
        {
            Release(ref esink);
            Release(ref edge);
        }
    }

    private void RecreateDeviceResources()
    {
        ReleaseGraphics();
        if (_disposed || _hwnd == HWND.Null) return;
        try
        {
            InitGraphics();
            if (_pxWidth > 0 && _pxHeight > 0) ResizeSwapChain(_pxWidth, _pxHeight, _dpiScale);
        }
        catch (Exception ex)
        {
            ReleaseGraphics();
            // A few tries cover a driver reset; after that, stop instead of rebuilding 24 times a second.
            if (++_recreateFailures >= MaxRecreateFailures) Fail(ex);
            else FailureReason = ex;
        }
    }

    private void Fail(Exception ex)
    {
        Failed = true;
        FailureReason = ex;
        ReleaseGraphics();
    }

    private void ReleaseGraphics()
    {
        _pileBrushTop = double.NaN;
        _groundBrushHeight = double.NaN;
        _spiceHazeHeight = double.NaN;
        Release(ref _pileBrush);
        Release(ref _groundBrush);
        Release(ref _iceBrush);
        Release(ref _spiceHazeBrush);
        Release(ref _snowStops);
        Release(ref _iceStops);
        Release(ref _spiceHazeStops);
        Release(ref _roundStroke);
        Release(ref _flakeBrush);
        Release(ref _grainBrush);
        Release(ref _edgeBrush);
        Release(ref _crystalBrush);
        Release(ref _dropBrush);
        Release(ref _iceShineBrush);
        Release(ref _glintBrush);
        Release(ref _spiceDustBrush);
        Release(ref _spiceGoldBrush);
        Release(ref _spiceBlueBrush);
        Release(ref _targetBitmap);
        Release(ref _d2dCtx);
        Release(ref _d2dDevice);
        Release(ref _d2dFactory);
        Release(ref _dcompVisual);
        Release(ref _dcompTarget);
        Release(ref _dcompDevice);
        Release(ref _swapChain);
        Release(ref _dxgiFactory);
        Release(ref _dxgiDevice);
        Release(ref _d3dDevice);
    }

    public void Close() => Dispose();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsVisible = false;
        ReleaseGraphics();
        if (_hwnd != HWND.Null)
        {
            PInvoke.DestroyWindow(_hwnd);
            _hwnd = HWND.Null;
        }
        Closed?.Invoke(this, EventArgs.Empty);
    }

    private static D2D_MATRIX_3X2_F Matrix3x2(System.Numerics.Matrix3x2 m) =>
        System.Runtime.CompilerServices.Unsafe.As<System.Numerics.Matrix3x2, D2D_MATRIX_3X2_F>(ref m);

    private static void Release<T>(ref T? obj) where T : class
    {
        if (obj != null) { Marshal.FinalReleaseComObject(obj); obj = null; }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr value);

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(
        IntPtr pAdapter, int driverType, IntPtr software, uint flags,
        IntPtr pFeatureLevels, uint featureLevels, uint sdkVersion,
        out ID3D11Device ppDevice, IntPtr pFeatureLevel, out IntPtr ppImmediateContext);
}
