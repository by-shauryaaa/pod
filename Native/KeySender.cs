using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

// Key presses pod sends itself. They carry a mark, so its own keyboard hook lets them through.
internal static class KeySender
{
    [StructLayout(LayoutKind.Sequential)] private struct KeyPress { public ushort Vk, Scan; public uint Flags, Time; public nuint Extra; }
    // Windows' INPUT: the unused part makes room for its larger mouse variant.
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public KeyPress Key; private readonly ulong _unused; }

    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint code, uint kind);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);

    public static readonly nuint OurMark = 0x706F64; // "pod"
    private const uint Extended = 1, Up = 2, Unicode = 4;
    private const int Shift = 0x10, Ctrl = 0x11, Alt = 0x12, LeftWin = 0x5B, RightWin = 0x5C, Insert = 0x2D, V = 0x56;

    public static bool AnyModifierDown()
    {
        foreach (int vk in new[] { Shift, Ctrl, Alt, LeftWin, RightWin }) if (GetAsyncKeyState(vk) < 0) return true;
        return false;
    }

    public static void Tap(int vk) => Chord(vk);

    public static void Send(PasteKeys keys)
    {
        if (keys == PasteKeys.ShiftInsert) Chord(Shift, Insert);
        else if (keys == PasteKeys.CtrlShiftV) Chord(Ctrl, Shift, V);
        else Chord(Ctrl, V);
    }

    public static void Type(string text)
    {
        var inputs = new List<Input>();
        foreach (char c in text)
        {
            inputs.Add(new Input { Type = 1, Key = new KeyPress { Scan = c, Flags = Unicode, Extra = OurMark } });
            inputs.Add(new Input { Type = 1, Key = new KeyPress { Scan = c, Flags = Unicode | Up, Extra = OurMark } });
        }
        Send(inputs);
    }

    // Presses in order, releases in reverse.
    private static void Chord(params int[] keys)
    {
        var inputs = new List<Input>();
        foreach (int vk in keys) inputs.Add(Key(vk, 0));
        for (int i = keys.Length - 1; i >= 0; i--) inputs.Add(Key(keys[i], Up));
        Send(inputs);
    }

    private static Input Key(int vk, uint flags) => new()
    {
        Type = 1,
        Key = new KeyPress { Vk = (ushort)vk, Scan = (ushort)MapVirtualKeyW((uint)vk, 0), Flags = flags | (vk == Insert ? Extended : 0), Extra = OurMark }
    };

    private static void Send(List<Input> inputs) => SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Input>());
}
