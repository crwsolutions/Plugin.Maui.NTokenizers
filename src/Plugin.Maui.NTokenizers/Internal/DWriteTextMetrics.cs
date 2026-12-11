using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Plugin.Maui.NTokenizers.Internal;

/// <summary>
/// First-line baseline distance (layout-box top to baseline) per font family and
/// size, measured through DirectWrite — the same engine Win2D lays text out with
/// on Windows.
///
/// Why this exists: the canvas bounding-box <c>DrawString</c> overload pins each
/// run's layout-box top to y, and DirectWrite places the first-line baseline at
/// the font's ascent. Families therefore disagree on where their baseline sits
/// (measured at 14 px: Segoe UI 15.11, Consolas 12.88), which lifts a monospace
/// run a few pixels above the proportional text sharing its line. The renderer
/// shifts a run by the difference of two baselines to put mixed-font runs on one
/// baseline — the semantics a terminal has for free.
///
/// The library targets net11.0 cross-platform, so it cannot reference Win2D or a
/// DWrite projection: this is handwritten COM interop (vtable slots and IIDs from
/// the SDK's dwrite.h), mirroring <see cref="WindowsFontLoader"/>. Off Windows —
/// or on any measurement failure — <see cref="GetBaseline"/> returns 0 and callers
/// keep top-aligned drawing (the behavior before this measurement existed).
/// </summary>
internal static class DWriteTextMetrics
{
    // Vtable layout verified against dwrite.h (SDK 10.0.26100.0). Note the header
    // quirk: the SetFont*/GetFont* family of IDWriteTextLayout is declared on the
    // layout interface itself — IDWriteTextFormat has only 25 methods of its own —
    // so GetLineMetrics sits at 3 (IUnknown) + 25 + 31 = 59, not at the slot an
    // IDWriteTextFormat-first count would give. Cross-checked at runtime against
    // Win2D's CanvasTextLayout.LineMetrics (identical values, see win2d-layout-probe).
    //   IDWriteFactory    : IUnknown (21 own methods)     → CreateTextFormat 15, CreateTextLayout 18
    //   IDWriteTextLayout : IDWriteTextFormat (25 methods) → GetLineMetrics 59
    // IIDs: factory b859ee5a-d838-4b5b-a2e8-1adc7d93db48,
    //       layout 53737037-6d14-410b-9bfe-0b182bb70961.
    private const int SlotFactoryCreateTextFormat = 15;
    private const int SlotFactoryCreateTextLayout = 18;
    private const int SlotLayoutGetLineMetrics = 59;

    private const int FactoryTypeShared = 0; // enum DWRITE_FACTORY_TYPE: SHARED first, no explicit value

    private static readonly Guid s_iidIDWriteFactory = new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");

    // (family, size) → baseline. 0 = unavailable (non-Windows, DWrite failure): callers
    // then keep top-aligned drawing. A measurement is deterministic per key, so results
    // — including failures — are cached permanently.
    private static readonly ConcurrentDictionary<string, float> _baselines = new(StringComparer.Ordinal);

    private static IntPtr _factory;
    private static readonly object _factoryLock = new();

    /// <summary>
    /// The first-line baseline distance of <paramref name="family"/> at
    /// <paramref name="fontSize"/> in DIPs, or 0 when it cannot be measured. An empty
    /// family asks DirectWrite for its system default — the same font the canvas draws
    /// an empty-family run with.
    /// </summary>
    public static float GetBaseline(string? family, float fontSize)
    {
        if (!OperatingSystem.IsWindows() || family is null || fontSize <= 0)
        {
            return 0;
        }

        var key = family + "\0" + fontSize.ToString(CultureInfo.InvariantCulture);
        if (_baselines.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var baseline = Measure(family, fontSize);
        _baselines[key] = baseline;
        return baseline;
    }

    private static float Measure(string family, float fontSize)
    {
        if (!TryGetFactory(out var factory))
        {
            return 0;
        }

        // The baseline is a font property, so any probe text works; "Hg" keeps shaping
        // out of the way. Weight/style/stretch are the DWrite normals: a family keeps
        // its vertical metrics across weights.
        const string probe = "Hg";
        const float hugeExtent = 1_000_000f; // one line, no wrapping

        var createTextFormat = Slot<CreateTextFormatFn>(factory, SlotFactoryCreateTextFormat);
        var createTextLayout = Slot<CreateTextLayoutFn>(factory, SlotFactoryCreateTextLayout);

        var hr = createTextFormat(factory, family, IntPtr.Zero /* system font collection */, 400 /* normal */, 0 /* normal */, 5 /* normal */, fontSize, "en-us", out var format);
        if (hr != 0)
        {
            return 0;
        }

        try
        {
            hr = createTextLayout(factory, probe, (uint)probe.Length, format, hugeExtent, hugeExtent, out var layout);
            if (hr != 0)
            {
                return 0;
            }

            try
            {
                // Pinned heap buffer (no unsafe): the callee writes all 24 bytes.
                var metrics = new LineMetrics[1];
                var pinned = GCHandle.Alloc(metrics, GCHandleType.Pinned);
                try
                {
                    hr = Slot<GetLineMetricsFn>(layout, SlotLayoutGetLineMetrics)(layout, pinned.AddrOfPinnedObject(), 1, out var count);
                    return hr == 0 && count >= 1 ? metrics[0].Baseline : 0;
                }
                finally
                {
                    pinned.Free();
                }
            }
            finally
            {
                Marshal.Release(layout);
            }
        }
        finally
        {
            Marshal.Release(format);
        }
    }

    private static bool TryGetFactory(out IntPtr factory)
    {
        if (_factory != IntPtr.Zero)
        {
            factory = _factory;
            return true;
        }

        lock (_factoryLock)
        {
            if (_factory == IntPtr.Zero)
            {
                var iid = s_iidIDWriteFactory;
                if (DWriteCreateFactory(FactoryTypeShared, ref iid, out var created) == 0 && created != IntPtr.Zero)
                {
                    // QI for the factory IID so every vtable call uses the interface's
                    // own vtable even if the raw object is an aggregate. (Observed on
                    // current Windows: the QI is the identity, but the object's IUnknown
                    // subobject sits at a different offset — never call slot 0's family
                    // through a pointer that was not QI'd for the interface we use.)
                    // The raw reference is left held: the shared factory is a
                    // process-lifetime singleton anyway.
                    var hr = QueryInterface(created, ref iid, out var iface);
                    _factory = hr == 0 && iface != IntPtr.Zero ? iface : IntPtr.Zero;
                }
            }

            factory = _factory;
            return factory != IntPtr.Zero;
        }
    }

    private static int QueryInterface(IntPtr comObject, ref Guid iid, out IntPtr queried)
    {
        var vtable = Marshal.ReadIntPtr(comObject);
        var qi = Marshal.GetDelegateForFunctionPointer<QiFn>(Marshal.ReadIntPtr(vtable));
        return qi(comObject, ref iid, out queried);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QiFn(IntPtr self, ref Guid iid, out IntPtr queried);

    private static T Slot<T>(IntPtr comObject, int index) where T : Delegate
    {
        // Double indirection: offset 0 of a COM object is the vtable pointer; the
        // method address lives in the vtable at slot * pointer size.
        var vtable = Marshal.ReadIntPtr(comObject);
        return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(vtable, index * IntPtr.Size));
    }

    [DllImport("dwrite.dll", ExactSpelling = true)]
    private static extern int DWriteCreateFactory(int factoryType, ref Guid iid, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateTextFormatFn(
        IntPtr self,
        [MarshalAs(UnmanagedType.LPWStr)] string fontFamilyName,
        IntPtr fontCollection, // null: system font collection
        int fontWeight,
        int fontStyle,
        int fontStretch,
        float fontSize,
        [MarshalAs(UnmanagedType.LPWStr)] string localeName,
        out IntPtr textFormat);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateTextLayoutFn(
        IntPtr self,
        [MarshalAs(UnmanagedType.LPWStr)] string text,
        uint stringLength,
        IntPtr textFormat,
        float maxWidth,
        float maxHeight,
        out IntPtr textLayout);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetLineMetricsFn(
        IntPtr self,
        IntPtr lineMetrics,
        uint maxLineCount,
        out uint actualLineCount);

    // struct DWRITE_LINE_METRICS (dwrite.h), complete: the callee writes all 24 bytes.
    // The BOOL tail is a 4-byte Win32 BOOL, declared as int so the struct needs no
    // marshalling attributes and `Baseline` sits at offset 16.
    [StructLayout(LayoutKind.Sequential)]
    private struct LineMetrics
    {
        public uint Length;
        public uint TrailingWhitespaceLength;
        public uint NewlineLength;
        public float Height;
        public float Baseline;
        public int IsTrimmed;
    }
}