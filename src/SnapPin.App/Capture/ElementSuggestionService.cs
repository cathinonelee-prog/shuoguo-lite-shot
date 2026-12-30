using System.Windows;
using System.Windows.Automation;
using SnapPin.App.Services;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Capture;

internal sealed record ElementSuggestion(Rect LocalPixelRect, string Label);

/// <summary>
/// Finds the UI Automation element at a screen point together with its
/// ancestor chain. The screenshot overlay is temporarily given a tiny
/// hit-test hole at that point so ElementFromPoint sees the application below
/// it without hiding the overlay.
/// </summary>
internal static class ElementSuggestionService
{
    private const int MaxAncestorLevels = 32;
    private const int HoleHalfSize = 4;

    public static List<ElementSuggestion> FindChain(
        IntPtr overlayHandle,
        MonitorInfo monitor,
        double screenX,
        double screenY)
    {
        var result = new List<ElementSuggestion>();
        int localX = (int)Math.Round(screenX) - monitor.Bounds.X;
        int localY = (int)Math.Round(screenY) - monitor.Bounds.Y;

        AutomationElement? hit = null;
        bool holeApplied = false;
        try
        {
            holeApplied = ApplyHitTestHole(
                overlayHandle,
                localX,
                localY,
                monitor.Bounds.Width,
                monitor.Bounds.Height);
            hit = AutomationElement.FromPoint(new Point(screenX, screenY));
        }
        catch (Exception ex)
        {
            Log.Error("Element suggestion hit test failed.", ex);
        }
        finally
        {
            if (holeApplied)
            {
                NativeMethods.SetWindowRgn(overlayHandle, IntPtr.Zero, true);
            }
        }

        if (hit is null)
        {
            return result;
        }

        var monitorRect = new Rect(
            monitor.Bounds.X,
            monitor.Bounds.Y,
            monitor.Bounds.Width,
            monitor.Bounds.Height);
        uint ownProcess = (uint)Environment.ProcessId;
        AutomationElement? current = hit;
        var walker = TreeWalker.RawViewWalker;

        for (int depth = 0; current is not null && depth < MaxAncestorLevels; depth++)
        {
            AutomationElement? parent;
            try
            {
                if (Automation.Compare(current, AutomationElement.RootElement))
                {
                    break;
                }

                AutomationElement.AutomationElementInformation info = current.Current;
                var type = info.ControlType;
                Rect bounds = info.BoundingRectangle;
                if (info.ProcessId != ownProcess &&
                    !info.IsOffscreen &&
                    !bounds.IsEmpty &&
                    bounds.Width >= 2 &&
                    bounds.Height >= 2)
                {
                    Rect intersection = Rect.Intersect(bounds, monitorRect);
                    bool fitsMonitor = !intersection.IsEmpty &&
                                       intersection.Width >= bounds.Width - 2 &&
                                       intersection.Height >= bounds.Height - 2;
                    if (fitsMonitor)
                    {
                        var local = ToLocalPixelRect(intersection, monitor);
                        if (local.Width >= 2 && local.Height >= 2 &&
                            (result.Count == 0 || result[^1].LocalPixelRect != local))
                        {
                            string label = string.IsNullOrWhiteSpace(info.Name)
                                ? type.ProgrammaticName.Replace("ControlType.", string.Empty, StringComparison.Ordinal)
                                : info.Name.Trim();
                            if (label.Length > 48)
                            {
                                label = label[..48];
                            }

                            result.Add(new ElementSuggestion(local, label));
                        }
                    }
                }

                if (type == ControlType.Window)
                {
                    break;
                }

                parent = walker.GetParent(current);
            }
            catch (ElementNotAvailableException)
            {
                break;
            }
            catch (InvalidOperationException)
            {
                break;
            }
            catch (Exception ex)
            {
                Log.Error("Failed while walking the UI Automation element chain.", ex);
                break;
            }

            current = parent;
        }

        return result;
    }

    private static Rect ToLocalPixelRect(Rect screenRect, MonitorInfo monitor)
    {
        double left = Math.Clamp(screenRect.Left - monitor.Bounds.X, 0, monitor.Bounds.Width);
        double top = Math.Clamp(screenRect.Top - monitor.Bounds.Y, 0, monitor.Bounds.Height);
        double right = Math.Clamp(screenRect.Right - monitor.Bounds.X, 0, monitor.Bounds.Width);
        double bottom = Math.Clamp(screenRect.Bottom - monitor.Bounds.Y, 0, monitor.Bounds.Height);
        int snappedLeft = (int)Math.Round(left);
        int snappedTop = (int)Math.Round(top);
        int snappedRight = (int)Math.Round(right);
        int snappedBottom = (int)Math.Round(bottom);
        return new Rect(
            snappedLeft,
            snappedTop,
            Math.Max(0, snappedRight - snappedLeft),
            Math.Max(0, snappedBottom - snappedTop));
    }

    private static bool ApplyHitTestHole(
        IntPtr windowHandle,
        int localX,
        int localY,
        int windowWidth,
        int windowHeight)
    {
        IntPtr full = NativeMethods.CreateRectRgn(0, 0, windowWidth, windowHeight);
        if (full == IntPtr.Zero)
        {
            return false;
        }

        IntPtr hole = NativeMethods.CreateRectRgn(
            localX - HoleHalfSize,
            localY - HoleHalfSize,
            localX + HoleHalfSize + 1,
            localY + HoleHalfSize + 1);
        if (hole == IntPtr.Zero)
        {
            NativeMethods.DeleteObject(full);
            return false;
        }

        NativeMethods.CombineRgn(full, full, hole, NativeMethods.RGN_DIFF);
        NativeMethods.DeleteObject(hole);
        if (NativeMethods.SetWindowRgn(windowHandle, full, true) == 0)
        {
            NativeMethods.DeleteObject(full);
            return false;
        }

        // SetWindowRgn owns the region after a successful call.
        return true;
    }
}
