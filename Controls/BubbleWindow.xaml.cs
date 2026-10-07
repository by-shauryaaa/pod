using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace AgyPet.Controls;

public partial class BubbleWindow : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, int dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    private const int MONITOR_DEFAULTTONEAREST = 2;

    private double _lastPetLeft;
    private double _lastPetTop;
    private double _lastPetWidth = 120;
    private double _lastPetHeight = 120;

    public BubbleWindow()
    {
        InitializeComponent();

        BubbleControl.DisplayChanged += () =>
        {
            if (BubbleControl.Visibility == Visibility.Visible)
            {
                if (!IsVisible)
                {
                    Show();
                }
                UpdatePosition(_lastPetLeft, _lastPetTop, _lastPetWidth, _lastPetHeight);
            }
            else
            {
                Hide();
            }
        };

        SizeChanged += (s, e) =>
        {
            UpdatePosition(_lastPetLeft, _lastPetTop, _lastPetWidth, _lastPetHeight);
        };
    }

    public void UpdatePosition(double petLeft, double petTop, double petWidth, double petHeight)
    {
        _lastPetLeft = petLeft;
        _lastPetTop = petTop;
        _lastPetWidth = petWidth;
        _lastPetHeight = petHeight;

        if (BubbleControl.Visibility != Visibility.Visible)
        {
            Hide();
            return;
        }

        var pt = new POINT
        {
            X = (int)(petLeft + petWidth / 2),
            Y = (int)(petTop + petHeight / 2)
        };
        IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        Rect workArea = GetMonitorInfo(hMon, ref mi)
            ? new Rect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top)
            : new Rect(SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);

        UpdateLayout();
        double bubbleWidth = ActualWidth > 0 ? ActualWidth : (BubbleControl.ActualWidth > 0 ? BubbleControl.ActualWidth : 280);
        double bubbleHeight = ActualHeight > 0 ? ActualHeight : (BubbleControl.ActualHeight > 0 ? BubbleControl.ActualHeight : 110);
        const double gap = 6;

        // 1. Vertical placement: Above vs Below
        double idealTop = petTop - bubbleHeight - gap;
        bool isBelow = idealTop < workArea.Top + 10;
        double bubbleTop = isBelow ? (petTop + petHeight + gap) : idealTop;

        // 2. Horizontal alignment: Left vs Right vs Center
        double petCenterX = petLeft + petWidth / 2;
        HorizontalAlignment align;
        double bubbleLeft;

        // Threshold for edge docking: if pet is close to right edge
        if (petCenterX > workArea.Right - (bubbleWidth / 2 + 50) || petLeft + petWidth > workArea.Right - 80)
        {
            // Right edge: Align right edge of bubble to right edge of pet
            align = HorizontalAlignment.Right;
            bubbleLeft = (petLeft + petWidth) - bubbleWidth;
        }
        else if (petCenterX < workArea.Left + (bubbleWidth / 2 + 50) || petLeft < workArea.Left + 80)
        {
            // Left edge: Align left edge of bubble to left edge of pet
            align = HorizontalAlignment.Left;
            bubbleLeft = petLeft;
        }
        else
        {
            // Center
            align = HorizontalAlignment.Center;
            bubbleLeft = petCenterX - (bubbleWidth / 2);
        }

        // 3. Safety Clamping within monitor bounds
        double maxLeft = Math.Max(workArea.Left + 8, workArea.Right - bubbleWidth - 8);
        double maxTop = Math.Max(workArea.Top + 8, workArea.Bottom - bubbleHeight - 8);

        bubbleLeft = Math.Clamp(bubbleLeft, workArea.Left + 8, maxLeft);
        bubbleTop = Math.Clamp(bubbleTop, workArea.Top + 8, maxTop);

        Left = bubbleLeft;
        Top = bubbleTop;

        BubbleControl.SetPlacement(isBelow, align);
    }
}
