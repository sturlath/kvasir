using System.Globalization;
using System.Xml.Linq;
using Kvasir.Core.Model;

namespace Kvasir.Core.Publish.Drawings;

/// <summary>Which colours a drawing is drawn in.</summary>
public enum SvgColours
{
    /// <summary>Fixed colours on a white ground, for a file or a page.</summary>
    Page,

    /// <summary>The app's own colours, so the drawing follows light and dark.</summary>
    Screen,
}

/// <summary>A rectangle in a laid-out drawing.</summary>
public readonly record struct Box(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public double CenterX => X + (Width / 2);

    public double CenterY => Y + (Height / 2);

    public bool Overlaps(Box other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;

    /// <summary>True when the point is on the rectangle's edge, give or take half a unit.</summary>
    public bool HasOnEdge((double X, double Y) point) =>
        point.X >= X - .5 && point.X <= Right + .5 && point.Y >= Y - .5 && point.Y <= Bottom + .5
        && (Math.Abs(point.X - X) <= .5 || Math.Abs(point.X - Right) <= .5 || Math.Abs(point.Y - Y) <= .5 || Math.Abs(point.Y - Bottom) <= .5);
}

/// <summary>Where the boxes and arrows of a flow go.</summary>
public sealed record FlowLayout(
    IReadOnlyDictionary<string, Box> Boxes,
    IReadOnlyList<IReadOnlyList<(double X, double Y)>> Arrows,
    double Width,
    double Height);

/// <summary>
/// Draws a <see cref="Drawing"/> as SVG. Kvasir lays the picture out itself: no script and no
/// library. The picture is built from XML nodes, so every label is escaped text; it holds no
/// script, no link, no foreign object and no reference to anything outside it.
/// </summary>
public static class SvgDrawing
{
    private const double CharWidth = 7.1;
    private const double LineHeight = 17;
    private const double PadX = 14;
    private const double PadY = 10;
    private const double MinBoxWidth = 96;
    private const int WrapAt = 24;
    private const double RowGap = 48;
    private const double ColGap = 36;
    private const double Margin = 16;
    private const double LaneGap = 18;
    private const double ActorGap = 170;
    private const double MessageGap = 20;
    private const int SelfWrapAt = 16;
    private const double SelfLabelAt = 40;

    /// <summary>Room for the widest letters, where words must not run out of the picture.</summary>
    private const double WideCharWidth = 12;

    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    /// <summary>The file a drawing is kept in beside the brief.</summary>
    public static string FileName(Drawing drawing)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        return DrawingRules.IsId(drawing.Id)
            ? drawing.Id + ".svg"
            : throw new ArgumentException("That is not the id of a drawing.", nameof(drawing));
    }

    /// <summary>The drawing as SVG text.</summary>
    public static string Render(Drawing drawing, SvgColours colours = SvgColours.Page)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        if (DrawingRules.Problem(drawing.Kind, drawing.Title, drawing.Data) is { } problem)
        {
            throw new ArgumentException("The drawing can't be drawn: " + problem, nameof(drawing));
        }

        var palette = Palette.For(colours);
        var (content, width, height) = drawing.Kind == DrawingKind.Flow ? Flow(drawing.Data, palette) : Sequence(drawing.Data, palette);
        var root = new XElement(Svg + "svg",
            new XAttribute("viewBox", $"0 0 {N(width)} {N(height)}"),
            new XAttribute("width", N(width)),
            new XAttribute("height", N(height)),
            new XAttribute("role", "img"),
            new XAttribute("font-family", "system-ui, -apple-system, 'Segoe UI', Arial, sans-serif"),
            new XAttribute("font-size", "13"),
            new XElement(Svg + "title", drawing.Title),
            new XElement(Svg + "defs",
                new XElement(Svg + "marker",
                    new XAttribute("id", palette.Marker), new XAttribute("viewBox", "0 0 10 10"), new XAttribute("refX", "9"), new XAttribute("refY", "5"),
                    new XAttribute("markerWidth", "7"), new XAttribute("markerHeight", "7"), new XAttribute("orient", "auto-start-reverse"),
                    new XElement(Svg + "path", new XAttribute("d", "M0,0 L10,5 L0,10 z"), new XAttribute("fill", palette.Line)))));
        if (palette.Ground is { } ground)
        {
            root.Add(new XElement(Svg + "rect", new XAttribute("width", N(width)), new XAttribute("height", N(height)), new XAttribute("fill", ground)));
        }

        root.Add(content);
        return root.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>The same content as a short list, for a screen reader, a file read without its pictures and a field that takes text only.</summary>
    public static IReadOnlyList<string> AsText(Drawing drawing, Kvasir.Core.Text.Texts? language = null)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        return AsText(drawing.Kind, drawing.Data, language);
    }

    /// <summary>
    /// The name of the file when a drawing is attached somewhere. It holds a short hash of the
    /// picture, so a changed drawing is another file and sending the same one again changes nothing.
    /// </summary>
    public static string AttachmentName(Drawing drawing)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Render(drawing)));
        return $"kvasir-{drawing.Id}-{Convert.ToHexStringLower(hash)[..12]}.svg";
    }

    /// <inheritdoc cref="AsText(Drawing)"/>
    public static IReadOnlyList<string> AsText(DrawingKind kind, DrawingData data, Kvasir.Core.Text.Texts? language = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        var t = language ?? Kvasir.Core.Text.Texts.For(Kvasir.Core.Text.Language.English);
        if (kind == DrawingKind.Sequence)
        {
            var names = (data.Actors ?? []).ToDictionary(a => a.Id, a => a.Name, StringComparer.Ordinal);
            return [.. (data.Messages ?? []).Select(m =>
                $"{names.GetValueOrDefault(m.From, m.From)} → {names.GetValueOrDefault(m.To, m.To)}: {(m.Reply ? t.Format("{0} (reply)", m.Text) : m.Text)}")];
        }

        var texts = (data.Boxes ?? []).ToDictionary(b => b.Id, b => b.Text, StringComparer.Ordinal);
        return [.. (data.Arrows ?? []).Select(a =>
            $"{texts.GetValueOrDefault(a.From, a.From)} → {texts.GetValueOrDefault(a.To, a.To)}{(string.IsNullOrWhiteSpace(a.Label) ? "" : $" ({a.Label})")}")];
    }

    // ---- Flow

    /// <summary>
    /// Lays a flow out from the top down. Boxes are put in rows by their longest path from a start,
    /// ordered in a row by where the boxes above them are, and sized by their text. An arrow to the
    /// next row is a straight line; any other arrow goes around the right side in a lane of its own.
    /// </summary>
    public static FlowLayout Layout(DrawingData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var boxes = data.Boxes ?? [];
        var arrows = data.Arrows ?? [];
        var index = boxes.Select((b, i) => (b.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.Ordinal);
        var outgoing = boxes.Select(_ => new List<int>()).ToList();
        foreach (var arrow in arrows)
        {
            outgoing[index[arrow.From]].Add(index[arrow.To]);
        }

        // An arrow that points back at a box still being walked closes a loop. It is left out of the rows.
        var state = new int[boxes.Count];
        var back = new HashSet<(int, int)>();
        var order = new List<int>();
        for (var start = 0; start < boxes.Count; start++)
        {
            Walk(start);
        }

        void Walk(int at)
        {
            if (state[at] != 0)
            {
                return;
            }

            state[at] = 1;
            foreach (var next in outgoing[at])
            {
                if (state[next] == 1)
                {
                    back.Add((at, next));
                }
                else
                {
                    Walk(next);
                }
            }

            state[at] = 2;
            order.Add(at);
        }

        order.Reverse();
        var row = new int[boxes.Count];
        foreach (var at in order)
        {
            foreach (var next in outgoing[at].Where(next => !back.Contains((at, next))))
            {
                row[next] = Math.Max(row[next], row[at] + 1);
            }
        }

        var rows = Enumerable.Range(0, row.Max() + 1).Select(r => Enumerable.Range(0, boxes.Count).Where(i => row[i] == r).ToList()).ToList();

        // A box goes under the boxes that point at it, as far as its row allows.
        var place = new double[boxes.Count];
        for (var r = 0; r < rows.Count; r++)
        {
            if (r > 0)
            {
                var above = rows[r].ToDictionary(i => i, i =>
                {
                    var from = Enumerable.Range(0, boxes.Count).Where(p => row[p] < r && outgoing[p].Contains(i) && !back.Contains((p, i))).Select(p => place[p]).ToList();
                    return from.Count == 0 ? double.MaxValue : from.Average();
                });
                rows[r] = [.. rows[r].OrderBy(i => above[i]).ThenBy(i => i)];
            }

            for (var k = 0; k < rows[r].Count; k++)
            {
                place[rows[r][k]] = k - ((rows[r].Count - 1) / 2.0);
            }
        }

        var sizes = boxes.Select(Size).ToList();
        var rowWidths = rows.Select(r => r.Sum(i => sizes[i].Width) + (ColGap * (r.Count - 1))).ToList();
        var inner = rowWidths.Max();
        var rects = new Dictionary<string, Box>(StringComparer.Ordinal);
        var y = Margin;
        var positions = new Box[boxes.Count];
        for (var r = 0; r < rows.Count; r++)
        {
            var height = rows[r].Max(i => sizes[i].Height);
            var x = Margin + ((inner - rowWidths[r]) / 2);
            foreach (var i in rows[r])
            {
                positions[i] = new Box(x, y + ((height - sizes[i].Height) / 2), sizes[i].Width, sizes[i].Height);
                rects[boxes[i].Id] = positions[i];
                x += sizes[i].Width + ColGap;
            }

            y += height + RowGap;
        }

        var bottom = y - RowGap + Margin;
        var lanes = 0;
        var paths = new List<IReadOnlyList<(double X, double Y)>>();
        foreach (var arrow in arrows)
        {
            var from = index[arrow.From];
            var to = index[arrow.To];
            var a = positions[from];
            var b = positions[to];
            if (row[to] == row[from] + 1)
            {
                paths.Add([(a.CenterX, a.Bottom), (b.CenterX, b.Y)]);
            }
            else if (row[to] == row[from] && Math.Abs(rows[row[from]].IndexOf(from) - rows[row[to]].IndexOf(to)) == 1)
            {
                paths.Add(a.X < b.X ? [(a.Right, a.CenterY), (b.X, b.CenterY)] : [(a.X, a.CenterY), (b.Right, b.CenterY)]);
            }
            else
            {
                // Around the right side. Each such arrow has a lane of its own, so no two run on top of each other.
                var lane = Margin + inner + LaneGap + (lanes++ * LaneGap);
                paths.Add([(a.Right, a.CenterY), (lane, a.CenterY), (lane, b.CenterY), (b.Right, b.CenterY)]);
            }
        }

        var width = Margin + inner + (lanes == 0 ? 0 : LaneGap * (lanes + 1)) + Margin;
        return new FlowLayout(rects, paths, width, bottom);
    }

    private static (IReadOnlyList<XElement> Content, double Width, double Height) Flow(DrawingData data, Palette palette)
    {
        var layout = Layout(data);
        var content = new List<XElement>();
        var arrows = data.Arrows ?? [];
        for (var i = 0; i < arrows.Count; i++)
        {
            var path = layout.Arrows[i];
            content.Add(Line(path, palette, dashed: false));
            if (!string.IsNullOrWhiteSpace(arrows[i].Label))
            {
                // On the longest stretch of the arrow, so a label of an arrow around the side sits beside it.
                var at = Enumerable.Range(0, path.Count - 1).MaxBy(k => Math.Abs(path[k].X - path[k + 1].X) + Math.Abs(path[k].Y - path[k + 1].Y));
                content.Add(Label(arrows[i].Label!, (path[at].X + path[at + 1].X) / 2, ((path[at].Y + path[at + 1].Y) / 2) - 4, palette));
            }
        }

        foreach (var box in data.Boxes ?? [])
        {
            var rect = layout.Boxes[box.Id];
            content.Add(box.Shape switch
            {
                BoxShape.Decision => new XElement(Svg + "polygon",
                    new XAttribute("points", $"{N(rect.CenterX)},{N(rect.Y)} {N(rect.Right)},{N(rect.CenterY)} {N(rect.CenterX)},{N(rect.Bottom)} {N(rect.X)},{N(rect.CenterY)}"),
                    new XAttribute("fill", palette.Decision), new XAttribute("stroke", palette.Line), new XAttribute("stroke-width", "1.3")),
                _ => new XElement(Svg + "rect",
                    new XAttribute("x", N(rect.X)), new XAttribute("y", N(rect.Y)), new XAttribute("width", N(rect.Width)), new XAttribute("height", N(rect.Height)),
                    new XAttribute("rx", N(box.Shape == BoxShape.End ? rect.Height / 2 : 6)),
                    new XAttribute("fill", box.Shape == BoxShape.End ? palette.End : palette.Step), new XAttribute("stroke", palette.Line), new XAttribute("stroke-width", "1.3")),
            });
            content.Add(Text(Wrap(box.Text), rect.CenterX, rect.CenterY, palette.Text));
        }

        return (content, layout.Width, layout.Height);
    }

    private static (double Width, double Height) Size(DrawingBox box)
    {
        var lines = Wrap(box.Text);
        var width = Math.Max(MinBoxWidth, (lines.Max(l => l.Length) * CharWidth) + (2 * PadX));
        var height = (lines.Count * LineHeight) + (2 * PadY);

        // A diamond holds its text in its middle, so it needs more room around it.
        return box.Shape == BoxShape.Decision ? ((width * 1.5) + 8, (height * 1.7) + 8) : (width, height);
    }

    // ---- Sequence

    private static (IReadOnlyList<XElement> Content, double Width, double Height) Sequence(DrawingData data, Palette palette)
    {
        var actors = data.Actors ?? [];
        var messages = data.Messages ?? [];
        var column = actors.Select((a, i) => (a.Id, X: Margin + (ActorGap / 2) + (i * ActorGap))).ToDictionary(p => p.Id, p => p.X, StringComparer.Ordinal);
        var heads = actors.Select(a => Wrap(a.Name, 18)).ToList();
        var headHeight = (heads.Max(h => h.Count) * LineHeight) + (2 * PadY);
        var content = new List<XElement>();

        // A message that an actor sends to itself is drawn as a small loop to the right of its line.
        var y = Margin + headHeight + MessageGap;
        var rows = new List<(DrawingMessage Message, IReadOnlyList<string> Lines, double Y)>();
        var width = Margin + (actors.Count * ActorGap) + Margin;
        foreach (var message in messages)
        {
            var self = string.Equals(message.From, message.To, StringComparison.Ordinal);
            var lines = Wrap(message.Text, self ? SelfWrapAt : Math.Max(16, (int)(((Math.Abs(column[message.From] - column[message.To]) - 16) / CharWidth))));
            y += lines.Count * LineHeight;
            rows.Add((message, lines, y));
            y += self ? 22 + MessageGap : MessageGap;
            if (self)
            {
                // The words of a message to oneself stand to the right of the actor's line. On the
                // last actor they would run out of the picture, so the picture is made wide enough.
                width = Math.Max(width, column[message.From] + SelfLabelAt + (lines.Max(l => l.Length) * WideCharWidth) + Margin);
            }
        }

        var bottom = y + 6;
        for (var i = 0; i < actors.Count; i++)
        {
            var x = column[actors[i].Id];
            content.Add(new XElement(Svg + "line",
                new XAttribute("x1", N(x)), new XAttribute("y1", N(Margin + headHeight)), new XAttribute("x2", N(x)), new XAttribute("y2", N(bottom)),
                new XAttribute("stroke", palette.Faint), new XAttribute("stroke-width", "1.2"), new XAttribute("stroke-dasharray", "4 4")));
            var headWidth = Math.Min(ActorGap - 14, Math.Max(MinBoxWidth, (heads[i].Max(l => l.Length) * CharWidth) + (2 * PadX)));
            content.Add(new XElement(Svg + "rect",
                new XAttribute("x", N(x - (headWidth / 2))), new XAttribute("y", N(Margin)), new XAttribute("width", N(headWidth)), new XAttribute("height", N(headHeight)),
                new XAttribute("rx", "6"), new XAttribute("fill", palette.Step), new XAttribute("stroke", palette.Line), new XAttribute("stroke-width", "1.3")));
            content.Add(Text(heads[i], x, Margin + (headHeight / 2), palette.Text));
        }

        foreach (var (message, lines, at) in rows)
        {
            var from = column[message.From];
            var to = column[message.To];
            if (string.Equals(message.From, message.To, StringComparison.Ordinal))
            {
                content.Add(Line([(from, at + 4), (from + 34, at + 4), (from + 34, at + 22), (from, at + 22)], palette, message.Reply));
                content.Add(Text(lines, from + SelfLabelAt, at - ((lines.Count - 1) * LineHeight / 2) - 6, palette.Text, anchor: "start"));
                continue;
            }

            content.Add(Line([(from, at + 4), (to, at + 4)], palette, message.Reply));
            content.Add(Text(lines, (from + to) / 2, at - ((lines.Count - 1) * LineHeight / 2) - 6, palette.Text));
        }

        return (content, width, bottom + Margin);
    }

    // ---- Parts

    private static XElement Line(IReadOnlyList<(double X, double Y)> points, Palette palette, bool dashed)
    {
        var line = new XElement(Svg + "polyline",
            new XAttribute("points", string.Join(" ", points.Select(p => $"{N(p.X)},{N(p.Y)}"))),
            new XAttribute("fill", "none"), new XAttribute("stroke", palette.Line), new XAttribute("stroke-width", "1.4"),
            new XAttribute("marker-end", $"url(#{palette.Marker})"));
        if (dashed)
        {
            line.Add(new XAttribute("stroke-dasharray", "6 4"));
        }

        return line;
    }

    /// <summary>A label on an arrow. Its outline has the colour of the ground, so the arrow does not run through the letters.</summary>
    private static XElement Label(string text, double x, double y, Palette palette) =>
        new(Svg + "text",
            new XAttribute("x", N(x)), new XAttribute("y", N(y)), new XAttribute("text-anchor", "middle"), new XAttribute("font-size", "12"),
            new XAttribute("fill", palette.Text), new XAttribute("stroke", palette.Halo), new XAttribute("stroke-width", "4"), new XAttribute("paint-order", "stroke"),
            text.Trim());

    /// <summary>Lines of text centred on a point.</summary>
    private static XElement Text(IReadOnlyList<string> lines, double x, double centerY, string fill, string anchor = "middle")
    {
        var first = centerY - ((lines.Count - 1) * LineHeight / 2) + 4.5;
        return new XElement(Svg + "text",
            new XAttribute("text-anchor", anchor), new XAttribute("fill", fill),
            lines.Select((line, i) => new XElement(Svg + "tspan", new XAttribute("x", N(x)), new XAttribute("y", N(first + (i * LineHeight))), line)));
    }

    /// <summary>Breaks a label into lines at spaces. A word longer than a line is cut.</summary>
    internal static IReadOnlyList<string> Wrap(string text, int width = WrapAt)
    {
        var lines = new List<string>();
        var current = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var rest = word;
            while (rest.Length > width)
            {
                if (current.Length > 0)
                {
                    lines.Add(current);
                    current = "";
                }

                // Never cut between the two halves of a character outside the basic plane.
                var cut = char.IsHighSurrogate(rest[width - 1]) ? width - 1 : width;
                lines.Add(rest[..cut]);
                rest = rest[cut..];
            }

            if (current.Length == 0)
            {
                current = rest;
            }
            else if (current.Length + 1 + rest.Length <= width)
            {
                current += " " + rest;
            }
            else
            {
                lines.Add(current);
                current = rest;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines.Count == 0 ? [""] : lines;
    }

    /// <summary>
    /// A coordinate with one decimal: scaled by ten, rounded to a whole number, scaled back. Done by
    /// hand, so a value such as 225.95, which a double holds a hair below, draws the same on every
    /// .NET version; Math.Round(value, 1) rounds it down since .NET 11.
    /// </summary>
    private static string N(double value) => (Math.Round(value * 10) / 10).ToString("0.#", CultureInfo.InvariantCulture);

    private sealed record Palette(string Marker, string? Ground, string Line, string Faint, string Text, string Halo, string Step, string Decision, string End)
    {
        public static Palette For(SvgColours colours) => colours == SvgColours.Screen
            ? new("kv-arrow-screen", null, "var(--muted)", "var(--line)", "var(--text)", "var(--surface)", "var(--surface-2)", "var(--warn-soft)", "var(--accent-soft)")
            : new("kv-arrow", "#ffffff", "#4b5563", "#9ca3af", "#1f2328", "#ffffff", "#f0eee9", "#fbefd9", "#e3ecf6");
    }
}
