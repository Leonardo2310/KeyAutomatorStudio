using KeyAutomatorStudio.Core;

namespace KeyAutomatorStudio.UI.Services;

public enum KeyboardProfile { Portable, Full, Tkl, Compact75, Compact65, Compact60, Pad }
public sealed record KeySlot(InputDescriptor Id, string Face, double X, double Y,
    double Width = 1, double Height = 1, bool IsoEnter = false);

public static class KeyboardGeometry
{
    private static InputDescriptor Scan(int code, bool extended = false) => new(InputKind.ScanCode, code, extended,
        code switch { 29 => Modifier.Control, 42 or 54 => Modifier.Shift, 56 => Modifier.Alt,
            91 or 92 => Modifier.Windows, _ => Modifier.None });

    public static KeySlot[] Build(KeyboardProfile profile, bool iso)
    {
        var keys = new List<KeySlot>();
        bool wide = profile is KeyboardProfile.Full or KeyboardProfile.Tkl;
        bool laptop = profile == KeyboardProfile.Portable;
        bool compact = profile is KeyboardProfile.Compact75 or KeyboardProfile.Compact65;
        double top = profile is KeyboardProfile.Compact60 or KeyboardProfile.Compact65 or KeyboardProfile.Pad ? 0 : .92;
        void Add(int code, string face, double x, double y, double width = 1, double height = 1, bool ext = false)
            => keys.Add(new(Scan(code, ext), face, x, top + y, width, height));
        void Row(int start, int count, double x, int y)
        {
            for (int i = 0; i < count; i++) Add(start + i, "", x + i, y);
        }
        void Arrow(int code, string face, double x, double y, double height = 1) =>
            Add(code, face, x, y, 1, height, true);
        void Pad(double x)
        {
            Add(69, "Num", x, 0, ext:true);
            Add(53, "/", x+1, 0, ext:true);
            Add(55, "×", x+2, 0);
            Add(74, "−", x+3, 0);
            Add(78, "+", x+3, 1, 1, 2);
            Add(28, "Enter", x+3, 3, 1, 2, true);
            for (int r = 0; r < 3; r++)
                for (int i = 0; i < 3; i++) Add(71+4*r+i, (7-3*r+i).ToString(), x+i, r+1);
            Add(82, "0", x, 4, 2);
            Add(83, "Del", x+2, 4);
        }
        if (profile == KeyboardProfile.Pad) { Pad(0); return keys.ToArray(); }
        if (top > 0)
        {
            Add(1, "Esc", 0, -top, 1, .73);
            for (int i = 0; i < 12; i++)
                Add(i < 10 ? 59+i : 87+i-10, $"F{i+1}", wide ? 2+i+i/4*.5 : 1.3+i*1.05, -top, 1, .73);
            if (!wide) Add(83, "Del", 14, -top, 1, .73, true);
        }
        Add(41, "", 0, 0);
        Row(2, 12, 1, 0);
        Add(14, "Backspace", 13, 0, 2);
        Add(15, "Tab", 0, 1, 1.5);
        Row(16, 12, 1.5, 1);
        Add(58, "Caps", 0, 2, 1.75);
        Row(30, 11, 1.75, 2);
        if (iso)
        {
            Add(43, "", 12.75, 2);
            keys.Add(new(Scan(28), "Enter", 13.5, top+1, 1.5, 2, true));
            Add(86, "", 1.25, 3);
        }
        else
        {
            Add(43, "", 13.5, 1, 1.5);
            Add(28, "Enter", 12.75, 2, 2.25);
        }
        Add(42, "Shift", 0, 3, iso ? 1.25 : 2.25);
        Row(44, 10, 2.25, 3);
        Add(54, "Shift", 12.25, 3, compact ? 1.75 : 2.75);
        Add(29, "Ctrl", 0, 4, 1.25);
        Add(91, "Win", 1.25, 4, 1.25, ext:true);
        Add(56, "Alt", 2.5, 4, 1.25);
        Add(57, "", 3.75, 4, laptop ? 5.75 : 6.25);
        if (laptop)
        {
            Add(56, "Alt", 9.5, 4, 1.25, ext:true);
            Add(29, "Ctrl", 10.75, 4, 1.25, ext:true);
            Arrow(75, "←", 12, 4.5, .5);
            Arrow(72, "↑", 13, 4, .5);
            Arrow(80, "↓", 13, 4.5, .5);
            Arrow(77, "→", 14, 4.5, .5);
        }
        else
        {
            Add(56, "Alt", 10, 4, compact ? 1 : 1.25, ext:true);
            Add(92, "Win", compact ? 11 : 11.25, 4, compact ? 1 : 1.25, ext:true);
            if (!compact) Add(93, "Menú", 12.5, 4, 1.25, ext:true);
            Add(29, "Ctrl", compact ? 12 : 13.75, 4, compact ? 1 : 1.25, ext:true);
        }
        if (wide || compact)
        {
            double x = wide ? 15.28 : 13;
            Arrow(75, "←", x, 4);
            Arrow(72, "↑", x+1, 3);
            Arrow(80, "↓", x+1, 4);
            Arrow(77, "→", x+2, 4);
            if (wide)
            {
                Arrow(82, "Ins", x, 0);
                Arrow(71, "Inicio", x+1, 0);
                Arrow(73, "PgUp", x+2, 0);
                Arrow(83, "Del", x, 1);
                Arrow(79, "Fin", x+1, 1);
                Arrow(81, "PgDn", x+2, 1);
                Add(55, "PrtSc", x, -top, 1, .73, true);
                Add(70, "ScrLk", x+1, -top, 1, .73);
                keys.Add(new(new(InputKind.VirtualKey, 19), "Pause", x+2, 0, 1, .73));
            }
            else
            {
                Arrow(71, "Inicio", 15, 0);
                Arrow(73, "PgUp", 15, 1);
                Arrow(81, "PgDn", 15, 2);
                Arrow(79, "Fin", 15, 3);
            }
        }
        if (profile == KeyboardProfile.Full) Pad(18.55);
        return keys.ToArray();
    }

    public static IEnumerable<KeySlot> Media => new[] { "Silencio", "Vol −", "Vol +", "Siguiente",
        "Anterior", "Detener", "Play / Pausa" }.Select((name, i) => new KeySlot(new(InputKind.VirtualKey, 173+i), name, 0, 0));

    public static IEnumerable<KeySlot> Extras(KeySlot[] visible)
    {
        var all = Build(KeyboardProfile.Full, true)
            .Concat(Enumerable.Range(13, 12).Select(i => new KeySlot(new(InputKind.VirtualKey, 111+i), $"F{i}", 0, 0)))
            .Concat(new[] { "Atrás", "Adelante", "Actualizar", "Parar", "Buscar", "Favoritos", "Inicio web" }
                .Select((t,i) => new KeySlot(new(InputKind.VirtualKey, 166+i), t, 0, 0)));
        return all.ExceptBy(visible.Select(x => x.Id), x => x.Id);
    }
}

