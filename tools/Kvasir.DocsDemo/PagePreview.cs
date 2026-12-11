using System.Globalization;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace Kvasir.DocsDemo;

/// <summary>
/// Shows a page of the made-up Confluence in a browser: its storage format turned into plain HTML,
/// in a plain wiki frame. Info panels, folded parts, code and pictures are drawn the way Confluence
/// shows them, in a look of its own. Used for the pictures and the example pages in docs/.
/// </summary>
public static class PagePreview
{
    private static readonly XNamespace Ac = "urn:ac";
    private static readonly XNamespace Ri = "urn:ri";
    private static readonly HashSet<string> Void = ["br", "hr", "img", "col"];

    public static string Index(DemoConfluence confluence)
    {
        var sb = new StringBuilder();
        sb.Append("<ul class=\"tree\">");
        Tree(confluence, DemoConfluence.FolderId, sb);
        sb.Append("</ul>");
        return Frame($"{DemoConfluence.FolderName}", [DemoConfluence.SpaceName], "<p class=\"byline\">Folder</p>" + sb, standalone: false);
    }

    private static void Tree(DemoConfluence confluence, string parent, StringBuilder sb)
    {
        foreach (var page in confluence.Pages.Where(p => p.ParentId == parent))
        {
            sb.Append(CultureInfo.InvariantCulture, $"<li><a href=\"/confluence-preview/{page.Id}\">{WebUtility.HtmlEncode(page.Title)}</a>");
            if (confluence.Pages.Any(p => p.ParentId == page.Id))
            {
                sb.Append("<ul>");
                Tree(confluence, page.Id, sb);
                sb.Append("</ul>");
            }

            sb.Append("</li>");
        }
    }

    public static string Render(DemoConfluence confluence, DemoPage page, bool standalone)
    {
        var root = XElement.Parse($"<root xmlns:ac=\"{Ac.NamespaceName}\" xmlns:ri=\"{Ri.NamespaceName}\">{page.Body}</root>", LoadOptions.PreserveWhitespace);
        var body = new StringBuilder();
        foreach (var node in root.Nodes())
        {
            foreach (var html in Convert(node, page, standalone))
            {
                body.Append(html is XElement e ? e.ToString(SaveOptions.DisableFormatting) : html.ToString());
            }
        }

        var children = confluence.Pages.Where(p => p.ParentId == page.Id).ToList();
        if (children.Count > 0)
        {
            body.Append("<div class=\"children\"><h3>Child pages</h3><ul>");
            foreach (var child in children)
            {
                body.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{(standalone ? "#" : $"/confluence-preview/{child.Id}")}\">{WebUtility.HtmlEncode(child.Title)}</a></li>");
            }

            body.Append("</ul></div>");
        }

        var trail = new List<string> { DemoConfluence.SpaceName, DemoConfluence.FolderName };
        var parents = new List<string>();
        for (var parent = confluence.Page(page.ParentId); parent is not null; parent = confluence.Page(parent.ParentId))
        {
            parents.Insert(0, parent.Title);
        }

        trail.AddRange(parents);
        var labels = page.Labels.Count == 0 ? "" : "<p class=\"labels\">" + string.Concat(page.Labels.Select(l => $"<span>{WebUtility.HtmlEncode(l)}</span>")) + "</p>";
        var byline = $"<p class=\"byline\">By {WebUtility.HtmlEncode(page.By)} · version {page.Version} · {page.Changed.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)}</p>";
        return Frame(page.Title, trail, byline + "<div class=\"page\">" + body + "</div>" + labels, standalone);
    }

    private static IEnumerable<XNode> Convert(XNode node, DemoPage page, bool standalone)
    {
        if (node is not XElement element)
        {
            yield return node is XCData cdata ? new XText(cdata.Value) : node;
            yield break;
        }

        if (element.Name == Ac + "structured-macro")
        {
            var name = (string?)element.Attribute(Ac + "name");
            var body = element.Element(Ac + "rich-text-body");
            var inner = body is null ? [] : body.Nodes().SelectMany(n => Convert(n, page, standalone)).ToList();
            switch (name)
            {
                case "info":
                    yield return new XElement("div", new XAttribute("class", "panel info"), new XElement("span", new XAttribute("class", "icon"), "i"), new XElement("div", inner));
                    break;
                case "expand":
                    var title = element.Elements(Ac + "parameter").FirstOrDefault(p => (string?)p.Attribute(Ac + "name") == "title")?.Value ?? "Click here to expand…";
                    yield return new XElement("details", new XAttribute("class", "expand"), new XElement("summary", title), new XElement("div", inner));
                    break;
                case "code":
                    yield return new XElement("pre", new XAttribute("class", "code"), element.Element(Ac + "plain-text-body")?.Value ?? "");
                    break;
                default:
                    yield return new XElement("div", inner);
                    break;
            }

            yield break;
        }

        if (element.Name == Ac + "image")
        {
            var file = (string?)element.Element(Ri + "attachment")?.Attribute(Ri + "filename") ?? "";
            var src = standalone && page.Files.TryGetValue(file, out var stored)
                ? $"data:{stored.MediaType};base64,{System.Convert.ToBase64String(stored.Content)}"
                : $"/confluence-preview/{page.Id}/files/{Uri.EscapeDataString(file)}";
            yield return new XElement("img", new XAttribute("src", src), new XAttribute("alt", file));
            yield break;
        }

        var copy = new XElement(element.Name.LocalName, element.Attributes().Where(a => a.Name.Namespace == XNamespace.None));
        copy.Add(element.Nodes().SelectMany(n => Convert(n, page, standalone)));
        if (!copy.Nodes().Any() && !Void.Contains(copy.Name.LocalName))
        {
            copy.Add(string.Empty);
        }

        yield return copy;
    }

    private static string Frame(string title, IReadOnlyList<string> trail, string content, bool standalone)
    {
        var crumbs = string.Join(" <span>/</span> ", trail.Select(WebUtility.HtmlEncode));
        var note = standalone
            ? "<div class=\"demo-note\">An example of a page Kvasir writes, from a made-up feature. Confluence shows the same content in its own look.</div>"
            : "<div class=\"demo-note\">Docs demo: a made-up Confluence site on this computer. Confluence shows the same content in its own look. <a href=\"/confluence-preview\">All pages</a></div>";
        return $$"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8"><title>{{WebUtility.HtmlEncode(title)}}</title>
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <style>
            body { margin: 0; font: 15px/1.55 -apple-system, "Segoe UI", Roboto, Helvetica, Arial, sans-serif; color: #172b4d; background: #fff; }
            .topbar { height: 44px; background: #f4f5f7; border-bottom: 1px solid #dfe1e6; display: flex; align-items: center; padding: 0 20px; gap: 10px; font-size: 13px; color: #5e6c84; }
            .topbar b { color: #172b4d; }
            .demo-note { background: #fffae6; border-bottom: 1px solid #f5e2a8; padding: 6px 20px; font-size: 12.5px; color: #5e4b00; }
            main { max-width: 860px; margin: 0 auto; padding: 24px 32px 64px; }
            .crumbs { font-size: 13px; color: #5e6c84; } .crumbs span { margin: 0 4px; color: #a5adba; }
            h1.title { font-size: 28px; font-weight: 600; margin: 10px 0 2px; }
            .byline { font-size: 12.5px; color: #6b778c; margin: 0 0 20px; }
            h1, h2, h3 { color: #172b4d; } .page h1 { font-size: 23px; } .page h2 { font-size: 20px; margin-top: 28px; } .page h3 { font-size: 16px; }
            table { border-collapse: collapse; margin: 12px 0; width: 100%; font-size: 14px; }
            th, td { border: 1px solid #c1c7d0; padding: 7px 10px; text-align: left; vertical-align: top; }
            th { background: #f4f5f7; font-weight: 600; }
            .panel.info { display: flex; gap: 10px; background: #deebff; border-radius: 3px; padding: 10px 14px; margin: 12px 0; }
            .panel .icon { flex: none; width: 18px; height: 18px; border-radius: 50%; background: #0052cc; color: #fff; font: bold 12px/18px Georgia, serif; text-align: center; margin-top: 3px; }
            .panel p { margin: 2px 0; }
            sub { font-size: 10px; color: #97a0af; }
            details.expand { margin: 12px 0; } details.expand summary { cursor: pointer; color: #0052cc; font-size: 14px; }
            details.expand > div { border-left: 2px solid #dfe1e6; padding: 4px 12px; margin-top: 6px; }
            pre.code, pre { background: #f4f5f7; border: 1px solid #dfe1e6; border-radius: 3px; padding: 10px 12px; font: 12.5px/1.45 Consolas, Menlo, monospace; white-space: pre-wrap; overflow-wrap: anywhere; max-height: 320px; overflow: auto; }
            code { background: #f4f5f7; padding: 0 3px; border-radius: 3px; font-family: Consolas, Menlo, monospace; font-size: 13px; }
            blockquote { border-left: 3px solid #c1c7d0; margin: 10px 0; padding: 2px 14px; color: #42526e; }
            img { max-width: 100%; border: 1px solid #ebecf0; border-radius: 3px; background: #fff; }
            a { color: #0052cc; text-decoration: none; } a:hover { text-decoration: underline; }
            .labels span { display: inline-block; background: #ebecf0; border-radius: 3px; padding: 1px 6px; margin-right: 6px; font-size: 12px; color: #42526e; }
            .children { border-top: 1px solid #dfe1e6; margin-top: 28px; padding-top: 8px; } .children h3 { font-size: 14px; color: #5e6c84; }
            ul.tree li { margin: 4px 0; }
            </style></head>
            <body>
            <div class="topbar"><b>acme</b> · Wiki · Spaces · {{DemoConfluence.SpaceName}}</div>
            {{note}}
            <main>
            <div class="crumbs">{{crumbs}}</div>
            <h1 class="title">{{WebUtility.HtmlEncode(title)}}</h1>
            {{content}}
            </main>
            </body></html>
            """;
    }
}
