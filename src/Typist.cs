using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Winnow;

/// A few letters that turn into more: ";addr" into an address.
sealed class Snip { public string Word { get; set; } = ""; public string Text { get; set; } = ""; }

/// Watches for those letters in other apps and types the rest. It only listens once there's at least one of them, remembers no more than the last few letters,
/// and never writes any down. Runs on the thread that hears the keyboard, where every key waits for it.
static class Typist
{
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder s, int size, uint flags, IntPtr layout);
    [DllImport("user32")] static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32")] static extern short GetKeyState(int vk);

    static volatile Snip[] all = [];
    static readonly StringBuilder typed = new();
    static readonly StringBuilder letter = new(8);
    static readonly byte[] keys = new byte[256];
    static uint last;

    /// Too long to type, so it's pasted instead. On the keyboard's thread.
    public static event Action<string>? Long;

    public static void Use(IEnumerable<Snip> snips) => all = [.. snips.Where(s => s.Word != "" && s.Text != "").OrderByDescending(s => s.Word.Length)];
    public static void Forget() => typed.Clear();

    static bool Down(int vk) => Native.GetAsyncKeyState(vk) < 0;

    /// With a sign at either end it can't be the start of a normal word, so it turns right away. "omw" waits for the space after it.
    public static bool AtOnce(string word) => !char.IsLetterOrDigit(word[0]) || !char.IsLetterOrDigit(word[^1]);

    /// A key went down. True: it's been dealt with, and shouldn't arrive.
    public static bool Hear(in Native.KbdHook k)
    {
        if (all.Length == 0) return false;
        if (k.vk is 0x10 or 0x11 or 0x12 or 0x14 or >= 0xA0 and <= 0xA5) return false; // Shift and the like, by themselves
        bool ctrl = Down(0x11), alt = Down(0x12);
        if (ctrl != alt || k.time - last > 8000) typed.Clear(); // both together write letters on some keyboards
        last = k.time;
        if (ctrl != alt) return false;
        if (k.vk == 8) { if (typed.Length > 0) typed.Length--; return false; }
        char c = Letter(k, ctrl);
        if (c < ' ') { typed.Clear(); return false; }
        typed.Append(c);
        if (typed.Length > 80) typed.Remove(0, typed.Length - 80);
        if (Match(typed.ToString()) is not var (snip, end) || WinKey.GameIsFullScreen()) return false;
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
        if (pid == Environment.ProcessId) return false; // you may be making one right now
        typed.Clear();
        Type(snip.Word.Length - (end == "" ? 1 : 0), Fill(snip.Text, DateTime.Now) + end);
        return true;
    }

    /// The one that was just finished, and what ended it.
    internal static (Snip snip, string end)? Match(string typed)
    {
        foreach (var s in all)
        {
            bool now = AtOnce(s.Word);
            string t = now ? typed : typed[..^1];
            if (!now && !" .,!?:;)".Contains(typed[^1])) continue;
            if (!t.EndsWith(s.Word, StringComparison.OrdinalIgnoreCase)) continue;
            int before = t.Length - s.Word.Length;
            if (before > 0 && (char.IsLetterOrDigit(t[before - 1]) || !now && t[before - 1] is '@' or '.' or '/' or '_' or '-')) continue;
            return (s, now ? "" : typed[^1].ToString());
        }
        return null;
    }

    internal static string Fill(string text, DateTime now) => text.Replace("{date}", now.ToShortDateString(), StringComparison.OrdinalIgnoreCase).Replace("{time}", now.ToShortTimeString(), StringComparison.OrdinalIgnoreCase);

    static void Type(int back, string text)
    {
        var send = new List<Native.Input>();
        if (Down(0x10)) { send.Add(Native.Key(0xA0, true)); send.Add(Native.Key(0xA1, true)); } // still held for the last letter
        for (int i = 0; i < back; i++) { send.Add(Native.Key(8, false)); send.Add(Native.Key(8, true)); }
        // A line break that's typed is Enter, and in a chat that would send it.
        bool paste = text.Length > 300 || text.Contains('\n') || text.Contains("{clipboard}", StringComparison.OrdinalIgnoreCase);
        if (!paste)
        {
            int cursor = text.IndexOf("{cursor}", StringComparison.OrdinalIgnoreCase);
            if (cursor >= 0) text = text.Remove(cursor, 8);
            foreach (char c in text) { send.Add(Native.Letter(c, false)); send.Add(Native.Letter(c, true)); }
            if (cursor >= 0) for (int i = cursor; i < text.Length; i++) { send.Add(Native.Key(0x25, false, true)); send.Add(Native.Key(0x25, true, true)); }
        }
        if (send.Count > 0) Native.Send([.. send]);
        if (paste) Long?.Invoke(text);
    }

    static char Letter(in Native.KbdHook k, bool altGr)
    {
        Array.Clear(keys);
        if (Down(0x10)) keys[0x10] = 0x80;
        if (altGr) keys[0x11] = keys[0x12] = 0x80;
        if ((GetKeyState(0x14) & 1) != 0) keys[0x14] = 1;
        letter.Clear();
        uint thread = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
        return ToUnicodeEx(k.vk, k.scan, keys, letter, 8, 4, GetKeyboardLayout(thread)) == 1 ? letter[0] : '\0'; // 4: without changing what the app itself gets
    }
}
