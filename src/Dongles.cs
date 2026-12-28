using System;
using System.Collections.Generic;
using System.Linq;

namespace Winnow;

/// One channel of a USB device. Reports start with their id, as Windows gives them.
abstract class Port
{
    public int Vendor, Product, Page, Usage;
    public string Name = "";
    public readonly List<string> Heard = []; // the start of what came back that wasn't an answer, for the log
    public abstract bool Write(byte[] report);
    public abstract byte[]? Read(int ms);
    public abstract bool SetFeature(byte[] report);
    public abstract byte[]? GetFeature(byte id, int size);

    /// Sends a request and waits for the report that answers it. Others in between belong to someone else.
    public T? Ask<T>(byte[] request, Func<byte[], T?> answer, int ms, int again = 0) where T : class
    {
        long end = Environment.TickCount64 + ms;
        do
        {
            if (!Write(request)) { if (Heard.Count < 6) Heard.Add("refused"); return null; }
            long until = again > 0 ? Math.Min(end, Environment.TickCount64 + again) : end;
            for (long left; (left = until - Environment.TickCount64) > 0;)
                if (Read((int)left) is { } f)
                {
                    if (answer(f) is { } found) return found;
                    if (Heard.Count < 6) Heard.Add(Convert.ToHexString(f, 0, Math.Min(12, f.Length)));
                }
        }
        while (Environment.TickCount64 < end);
        return null;
    }
}

/// What a wireless device said. Level is null when it's off, or won't say while it charges.
/// Silent: the base is there but didn't answer, which is worth showing for one that always should.
record Charge(string Name, string Kind, int? Level, bool Charging = false, bool Off = false, bool Silent = false);

/// Battery levels of devices on their own USB receiver or base, which Windows knows nothing about.
/// Each maker has its own way of asking. These were worked out by Battery Hub (github.com/DORON177/Battery-Hub, MIT).
static class Dongles
{
    const int Logitech = 0x046D, Razer = 0x1532, Mchose = 0x3837, GameSir = 0x3537, Astro = 0x9886;

    /// Which devices are worth opening at all.
    public static bool Known(int vendor, int product) => vendor switch
    {
        Logitech or GameSir => true,
        Mchose => MchoseNew.Contains(product) || MchoseOld.Contains(product),
        Astro => product == 0x002C,
        Razer => razer.ContainsKey(product),
        _ => false
    };

    public static List<Charge> Read(IReadOnlyList<Port> ports)
    {
        if (ports.Count == 0) return [];
        int vendor = ports[0].Vendor, product = ports[0].Product;
        Charge? one = (vendor, product) switch
        {
            (Logitech, 0x0B1C) => A50(ports),
            (Astro, _) => OldA50(ports),
            (Mchose, _) when MchoseNew.Contains(product) => MchoseMouse(ports),
            (Mchose, _) => OldMchoseMouse(ports),
            (GameSir, _) => Pad(ports, product),
            (Razer, _) => RazerDevice(ports, product),
            _ => null
        };
        return one != null ? [one] : vendor == Logitech && product != 0x0B1C ? LogitechDevices(ports) : [];
    }

    static byte[] Fill(int size, params byte[] start) { var b = new byte[size]; start.CopyTo(b, 0); return b; }
    static string Named(IReadOnlyList<Port> ports, string otherwise) => ports.Select(p => p.Name.Trim()).FirstOrDefault(n => n != "") ?? otherwise;

    // ---------- headsets ----------
    static Charge? A50(IReadOnlyList<Port> ports)
    {
        // Windows can show more than one channel with this number, and only one of them answers.
        var likely = ports.Where(p => p.Page == 0xFF32).OrderByDescending(p => p.Usage == 0x74).ToList();
        foreach (var port in likely)
            if (port.Ask(Fill(64, 2, 0x0C, 3, 0, 6, 0x0C), f => f.Length < 9 || f[0] != 2 || f[1] != 0x0C || f[2] <= 3 || f[4] != 6 || f[6] > 100 ? null : new Charge("Astro A50", "headset", f[6], f[8] != 0), 3000, 500) is { } found) return found;
        // Something else it should always know, to tell a headset that's out of reach from a base that has stopped listening.
        foreach (var port in likely) port.Ask<object>(Fill(64, 2, 0x0C, 3, 0, 0x0A, 0x0C), f => f.Length > 6 && f[1] == 0x0C && f[2] > 3 && f[4] == 0x0A ? port.Heard : null, 800, 400);
        return new("Astro A50", "headset", null, Off: true, Silent: true);
    }

    static Charge? OldA50(IReadOnlyList<Port> ports)
    {
        if (ports.FirstOrDefault(p => p.Page == 0xFF32 && p.Usage == 0x74) is not { } port) return null;
        static byte[]? Reply(byte[] f) => f.Length < 4 || f[0] != 2 || f[1] != 2 ? null : f;
        // The base keeps the last level after the headset is off, so ask whether it's there first.
        if (port.Ask(Fill(64, 2, 0x54), Reply, 1500) is not { } link) return null;
        if ((link[3] & 2) == 0) return new("Astro A50", "headset", null, Off: true);
        return port.Ask(Fill(64, 2, 0x7C), f => Reply(f) == null || (f[3] & 0x7F) is <= 3 or > 100 ? null : new Charge("Astro A50", "headset", f[3] & 0x7F, (f[3] & 0x80) != 0), 1500);
    }

    // ---------- MCHOSE mice ----------
    static readonly HashSet<int> MchoseNew = [0x1014, 0x1016, 0x1018, 0x101C, 0x101D, 0x4026, 0x4027, 0x4028, 0x4029, 0x402A, 0x4030, 0x4031, 0x4032, 0x4033, 0x4034, 0x4035, 0x4037, 0x4038, 0x403A, 0x403B, 0x403D, 0x403E, 0x4041];
    static readonly HashSet<int> MchoseOld = [0x1001, 0x4150, 0x4022, 0x100A, 0x100B, 0x100C, 0x1009];
    static IEnumerable<Port> MchosePorts(IReadOnlyList<Port> ports) => ports.Where(p => p.Page is 0xFF01 or 0xFF0B);

    static Charge? MchoseMouse(IReadOnlyList<Port> ports)
    {
        string name = Named(ports, "MCHOSE mouse");
        bool empty = false;
        foreach (var port in MchosePorts(ports))
            if (port.Ask(Fill(64, 0x4D, 1, 1, 0, 0, 9, 0, 0, 8), f =>
                {
                    if (f.Length < 21 || f[0] != 0x4D || f[4] != 0 || f[5] != 9 || f[8] == 0xFF || f[20] > 100) return null;
                    if (f[20] == 0) { empty = true; return null; } // not linked, though it says so now and then while it is
                    return new Charge(name, "mouse", f[20], f[19] == 1);
                }, 1200, 400) is { } found) return found;
        return empty ? new(name, "mouse", null, Off: true) : null;
    }

    static Charge? OldMchoseMouse(IReadOnlyList<Port> ports)
    {
        string name = Named(ports, "MCHOSE mouse");
        var ask = new byte[21];
        Array.Fill(ask, (byte)0xFF);
        ask[0] = 0x11;
        ask[1] = 6 ^ 0xFF;
        foreach (var port in MchosePorts(ports))
        {
            if (!port.SetFeature(ask)) continue;
            for (int i = 0; i < 6; i++)
            {
                System.Threading.Thread.Sleep(30);
                if (port.GetFeature(0x11, 21) is not { Length: >= 13 } f || f[0] != 0x11 || (f[1] ^ 0xFF) != 6) continue;
                int level = f[11] ^ 0xFF;
                if (level == 0) return new(name, "mouse", null, Off: true);
                if (level <= 100) return new(name, "mouse", level, (f[12] ^ 0xFF) == 1);
            }
        }
        return null;
    }

    // ---------- GameSir controllers ----------
    static readonly HashSet<int> Cyclone = [0x101D, 0x102A, 0x1053, 0x100B];
    static readonly HashSet<int> G7 = [0x10B7, 0x10B8, 0x10B9, 0x10CD, 0x10CE, 0x10C5, 0x10C6, 0x10FD, 0x10FE, 0x10C7, 0x10C8, 0x10C9, 0x10CA, 0x10CB, 0x10CC, 0x1032, 0x1033, 0x1034, 0x1035, 0x1036, 0x1037, 0x0913, 0x0914, 0x0929, 0x092A, 0x0927, 0x0928, 0x10FB, 0x10FC];

    /// It stays silent until it's told someone is listening, and again every second.
    static Charge? Pad(IReadOnlyList<Port> ports, int product)
    {
        // 0575 is a receiver with nothing on it, and only its name says which controller it's for.
        bool cyclone = Cyclone.Contains(product) || product == 0x0575 && ports.Any(p => p.Name.Contains("cyclone", StringComparison.OrdinalIgnoreCase));
        if (!cyclone && product != 0x0575 && !G7.Contains(product)) return null;
        string name = cyclone ? "GameSir Cyclone 2" : product == 0x0575 ? "GameSir controller" : "GameSir G7 Pro";
        bool empty = false;
        foreach (var port in ports.Where(p => p.Page == 0xFFF0).OrderByDescending(p => p.Usage == 0x40))
            if (port.Ask([0x0F, 0xF2, 0], f =>
                {
                    if (f.Length < 37 || f[0] != 0x12) return null;
                    if (f[36] == 0 && f[1] == 0 && f[2] == 0 && f[3] == 0 && f[4] == 0) empty = true; // sticks read 128 at rest
                    return f[36] is < 1 or > 100 ? null : new Charge(name, "controller", f[36], cyclone ? f[35] == 1 : (f[35] & 1) != 0);
                }, 2000, 700) is { } found) return found;
        return empty ? new(name, "controller", null, Off: true) : null;
    }

    // ---------- Logitech mice and keyboards ----------
    static List<Charge> LogitechDevices(IReadOnlyList<Port> ports)
    {
        var res = new List<Charge>();
        if (ports.FirstOrDefault(p => (p.Page, p.Usage) is (0xFF00, 2) or (0xFF43, 0x0202) or (0xFF43, 0x0302)) is not { } port) return res;
        string product = Named(ports, "Logitech device");
        bool receiver = product.Contains("receiver", StringComparison.OrdinalIgnoreCase);
        foreach (byte slot in receiver ? new byte[] { 1, 2, 3, 4, 5, 6 } : [0xFF])
        {
            // Returns what follows the header, an empty array when it refuses, or null when nobody's there.
            byte[]? Call(byte index, int fn, params byte[] with)
            {
                byte mark = (byte)(fn << 4 | 0x0A);
                var ask = Fill(20, 0x11, slot, index, mark);
                with.CopyTo(ask, 4);
                return port.Ask(ask, f => f.Length < 7 || f[1] != slot ? null : f[2] is 0xFF or 0x8F ? f[3] == index && f[4] == mark ? [] : null : f[2] == index && f[3] == mark ? f[4..] : null, 400);
            }
            byte Feature(int id) => Call(0, 0, (byte)(id >> 8), (byte)id) is { Length: > 0 } r ? r[0] : (byte)0;

            if (Call(0, 0, 0x10, 0x04) is not { Length: > 0 } first) continue;
            int? level = null;
            bool charging = false;
            if (first[0] != 0)
            {
                if (Call(first[0], 1) is not { Length: > 3 } b) continue;
                level = b[0] > 0 ? b[0] : (b[1] & 8) != 0 ? 100 : (b[1] & 4) != 0 ? 50 : (b[1] & 2) != 0 ? 20 : (b[1] & 1) != 0 ? 5 : null;
                charging = b[2] is 1 or 2 or 3;
                if (b[2] == 3) level = 100;
            }
            else if (Feature(0x1000) is > 0 and var old)
            {
                if (Call(old, 0) is not { Length: > 3 } b) continue;
                level = b[2] == 3 ? 100 : b[0] > 0 ? b[0] : null;
                charging = b[2] is 1 or 2 or 3 or 4;
            }
            else if (Feature(0x1001) is > 0 and var volts)
            {
                if (Call(volts, 0) is not { Length: > 3 } b) continue;
                level = FromVolts(b[0] << 8 | b[1]);
                charging = (b[2] & 0x80) != 0 && (b[2] & 7) < 2;
            }
            else continue;
            if (level is null or > 100 && !charging) continue;

            string name = receiver ? "Logitech device" : product, kind = "";
            if (Feature(0x0005) is > 0 and var about)
            {
                if (Call(about, 0) is { Length: > 0 } size)
                {
                    var text = new List<byte>();
                    while (text.Count < size[0] && Call(about, 1, (byte)text.Count) is { Length: > 0 } part) text.AddRange(part.Take(size[0] - text.Count));
                    string full = System.Text.Encoding.ASCII.GetString([.. text]).Trim('\0', ' ');
                    if (full != "") name = full;
                }
                kind = Call(about, 2) is { Length: > 0 } type ? type[0] switch { 0 or 1 or 2 => "keyboard", 3 or 4 or 5 => "mouse", 8 => "headset", _ => "" } : "";
            }
            res.Add(new(name, kind, level, charging));
        }
        return res;
    }

    static int FromVolts(int mv)
    {
        (int mv, int percent)[] curve = [(4190, 100), (4060, 90), (3980, 80), (3920, 70), (3870, 60), (3830, 50), (3790, 40), (3760, 30), (3730, 20), (3690, 10), (3500, 0)];
        if (mv >= curve[0].mv) return 100;
        for (int i = 1; i < curve.Length; i++)
            if (mv >= curve[i].mv) return curve[i].percent + (mv - curve[i].mv) * (curve[i - 1].percent - curve[i].percent) / (curve[i - 1].mv - curve[i].mv);
        return 0;
    }

    // ---------- Razer mice and keyboards ----------
    // The number each model answers to, then its product ids and name.
    static readonly Dictionary<int, (byte id, string name)> razer = new (byte id, string models)[]
    {
        (0xff, "1f Naga Epic; 24 25 Mamba 2012; 32 Ouroboros; 3e Naga Epic Chroma; 3f Naga Epic Chroma Dock; 44 45 Mamba; 7a 7b Viper Ultimate; 83 Basilisk X HyperSpeed"),
        (0x3f, "59 5a Lancehead; 72 Mamba; 73 Mamba Wireless; 7c 7d DeathAdder V2 Pro; 25a BlackWidow V3 Pro"),
        (0x1f, "62 Atheris; 6f Lancehead; 70 Lancehead Wireless; 77 80 Pro Click; 86 88 Basilisk Ultimate; 8f 90 Naga Pro; 94 95 Orochi V2; 9a Pro Click Mini; 9c DeathAdder V2 X HyperSpeed; 9e 9f Viper Mini SE; a4 Mouse Dock Pro; a5 a6 Viper V2 Pro; a7 a8 Naga V2 Pro; aa ab Basilisk V3 Pro; af b0 Cobra Pro; b3 Hyperpolling Wireless; b4 Naga V2 HyperSpeed; b6 b7 c2 c3 DeathAdder V3 Pro; b8 Viper V3 HyperSpeed; b9 Basilisk V3 X HyperSpeed; be bf DeathAdder V4 Pro; c0 c1 Viper V3 Pro; c4 c5 DeathAdder V3 HyperSpeed; c7 c8 Pro Click V2 Vertical Edition; cc cd Basilisk V3 Pro 35K; d0 d1 Pro Click V2; d3 d4 Basilisk Mobile; d6 d7 Basilisk V3 Pro 35K Phantom Green Edition; da db Cobra HyperSpeed; de df Viper V3 Pro SE; e0 Orochi V2 (2026); e2 e3 Basilisk V4 Pro; e7 Naga V3 Pro; e8 Naga V3 Pro HyperSpeed; ea eb Basilisk V4 HyperSpeed; e5 e6 Viper V4 Pro; 258 BlackWidow V3 Mini HyperSpeed; 292 DeathStalker V2 Pro; 298 DeathStalker V2 Pro TKL; 2b9 BlackWidow V4 Mini HyperSpeed; 2cd Joro; 2d4 BlackWidow V4 Low Profile Tenkeyless HyperSpeed; 2d7 BlackWidow V4 Tenkeyless HyperSpeed"),
        (0x9f, "25c BlackWidow V3 Pro; 271 BlackWidow V3 Mini HyperSpeed; 290 DeathStalker V2 Pro; 296 DeathStalker V2 Pro TKL; 2ba BlackWidow V4 Mini HyperSpeed; 2d2 BlackWidow V4 Low Profile Tenkeyless HyperSpeed; 2d5 BlackWidow V4 Tenkeyless HyperSpeed")
    }.SelectMany(g => g.models.Split("; ").SelectMany(m =>
    {
        var words = m.Split(' ');
        var ids = words.TakeWhile(w => w.Length >= 2 && w.All(Uri.IsHexDigit) && w == w.ToLowerInvariant()).ToList();
        return ids.Select(i => (Convert.ToInt32(i, 16), (g.id, "Razer " + string.Join(' ', words.Skip(ids.Count)))));
    })).ToDictionary(x => x.Item1, x => x.Item2);

    static Charge? RazerDevice(IReadOnlyList<Port> ports, int product)
    {
        var (id, name) = razer[product];
        string kind = name.Contains("Widow") || name.Contains("Stalker") || name.Contains("Joro") ? "keyboard" : "mouse";
        foreach (var port in ports.OrderByDescending(p => p.Page == 1 && p.Usage == 2))
        {
            byte[]? Call(byte command)
            {
                var ask = new byte[91]; // the report id, then 90 bytes
                ask[2] = id;
                ask[6] = 2;
                ask[7] = 7;
                ask[8] = command;
                for (int i = 3; i < 89; i++) ask[89] ^= ask[i];
                for (int send = 0; send < 3; send++)
                {
                    if (!port.SetFeature(ask)) return null;
                    for (int i = 0; i < 6; i++)
                    {
                        System.Threading.Thread.Sleep(40);
                        if (port.GetFeature(0, 91) is not { Length: >= 91 } f) return null;
                        if (f[1] is 0 or 1) continue;           // not done yet
                        if (f[7] != 7 || f[8] != command) break; // another program's answer, so ask again
                        if (f[1] == 2) return f[9..];
                        if (f[1] >= 5) return null;
                        break;
                    }
                }
                return null;
            }
            if (Call(0x80) is not { } level) continue;
            if (level[1] == 0) return new(name, kind, null, Off: true);
            return new(name, kind, (int)Math.Round(level[1] * 100 / 255.0), Call(0x84) is { } on && on[1] != 0);
        }
        return null;
    }
}
