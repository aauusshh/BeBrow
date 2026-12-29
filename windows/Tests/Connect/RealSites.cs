using Bebrow.Connecting;

namespace Bebrow.Tests;

/// <summary>Reads real websites the way a connected app gets them and, beside that, asks the browser itself which text it shows.
/// Both are put into files, so that every word that one of them lacks can be found: see compare.py.</summary>
static class RealSites
{
    /// <summary>All text that takes room on the page, in order, each with the reasons why a person may not see it. Written on
    /// its own and not with the help of eyes.js, which it checks.</summary>
    public const string Shown = """
        (() => {
          const out = [], frames = [];
          let last = null; // two pieces with a gap between them are two words, whatever the code says
          const upper = n => n.assignedSlot || n.parentElement || (n.parentNode && n.parentNode.host) || null;
          const why = (e, r, w) => {
            const s = new Set();
            let clear = 1;
            for (let n = e; n; n = upper(n)) {
              const c = w.getComputedStyle(n), b = n.getBoundingClientRect();
              clear *= parseFloat(c.opacity);
              if (n !== w.document.body && n !== w.document.documentElement && (c.overflow !== 'visible' || c.clip !== 'auto' || c.clipPath !== 'none') && (b.width <= 2 || b.height <= 2 || /rect\((0|1)px,? (0|1)px/.test(c.clip) || /inset\((50|100)%/.test(c.clipPath))) s.add('clipped');
            }
            if (clear < .1) s.add('transparent');
            const c = w.getComputedStyle(e);
            if (parseFloat(c.fontSize) < 5) s.add('tiny');
            if (/^rgba\(.*,\s*0(\.0\d*)?\)$/.test(c.webkitTextFillColor || c.color) && c.webkitBackgroundClip !== 'text') s.add('clear letters');
            if (r.right + w.scrollX <= 0 || r.bottom + w.scrollY <= 0) s.add('off the page');
            if (r.left + w.scrollX > w.document.documentElement.scrollWidth) s.add('off the page');
            return [...s].join(', ');
          };
          (function go(n, w) {
            if (n.nodeType === 3) {
              const t = n.data.replace(/\s+/g, ' ');
              if (!t.trim()) { if (out.length && out.at(-1).t) out.push({ t: ' ' }); return; }
              const e = n.assignedSlot || n.parentElement || (n.parentNode && n.parentNode.host);
              if (!e || w.getComputedStyle(e).visibility !== 'visible' || !e.checkVisibility()) return; // what is folded away has a size too
              const g = w.document.createRange(); g.selectNodeContents(n);
              const r = [...g.getClientRects()].filter(x => x.width > 0 && x.height > 0);
              if (!r.length) return;
              if (last && (Math.max(last.top, r[0].top) > Math.min(last.bottom, r[0].bottom) || Math.max(r[0].left - last.right, last.left - r[0].right) > 1.5)) out.push({ t: ' ' });
              last = r.at(-1);
              out.push({ t, w: why(e, r[0], w), in: e.tagName.toLowerCase() + (typeof e.className === 'string' && e.className ? '.' + e.className.trim().split(/\s+/).slice(0, 3).join('.') : '') });
              return;
            }
            if (n.nodeType !== 1 && n.nodeType !== 11 && n.nodeType !== 9) return;
            const tag = n.nodeType === 1 ? n.tagName : '';
            if (/^(SCRIPT|STYLE|NOSCRIPT|TEMPLATE|HEAD|TEXTAREA|SELECT)$/.test(tag)) return;
            if (tag === 'IFRAME' || tag === 'FRAME') {
              const b = n.getBoundingClientRect();
              try { const d = n.contentDocument; if (d && d.body) { if (b.width > 1 && b.height > 1) go(d.body, d.defaultView); return; } } catch { }
              if (b.width > 1 && b.height > 1 && w.getComputedStyle(n).visibility === 'visible') frames.push({ src: n.src, w: Math.round(b.width), h: Math.round(b.height) });
              return;
            }
            if (n.nodeType === 1 && w.getComputedStyle(n).display === 'none') return;
            const block = n.nodeType === 1 && !/^(inline|contents)/.test(w.getComputedStyle(n).display);
            if (block || tag === 'BR') out.push({ t: '\n' });
            for (const c of tag === 'SLOT' && n.assignedNodes().length ? n.assignedNodes() : (n.shadowRoot || n).childNodes) go(c, w);
            if (block) out.push({ t: '\n' });
          })(document.body, window);
          const controls = [];
          (function go(root, w) {
            for (const e of root.querySelectorAll('*')) {
              if (e.shadowRoot) go(e.shadowRoot, w);
              const role = e.getAttribute('role') || '';
              if (!/^(INPUT|BUTTON|SELECT|TEXTAREA|SUMMARY)$/.test(e.tagName) && !(e.tagName === 'A' && e.hasAttribute('href')) && !/^(button|link|checkbox|radio|switch|tab|menuitem|menuitemradio|menuitemcheckbox|option|combobox|textbox|searchbox|slider|spinbutton)$/.test(role)) continue;
              if (e.type === 'hidden') continue;
              const label = e.labels && e.labels[0], see = x => { const b = x.getBoundingClientRect(); return b.width > 2 && b.height > 2 && x.checkVisibility({ opacityProperty: true, visibilityProperty: true }) && b.right + w.scrollX > 0 && b.bottom + w.scrollY > 0; };
              if (!see(e) && !(label && see(label))) continue;
              controls.push({ tag: e.tagName.toLowerCase(), type: e.type || role, known: globalThis.eyes ? eyes.has(e) : null, inside: e.parentElement ? !!e.parentElement.closest('a[href], button, [role=button]') : false, name: (e.getAttribute('aria-label') || (label && label.innerText) || e.innerText || e.placeholder || e.title || e.value || '').replace(/\s+/g, ' ').trim().slice(0, 200), state: e.checked ?? e.getAttribute('aria-checked') ?? e.getAttribute('aria-selected') ?? e.getAttribute('aria-pressed') ?? '' });
            }
          })(document, window);
          return JSON.stringify({ title: document.title, url: location.href, inner: document.body.innerText, nodes: out, frames, controls });
        })()
        """;

    public static List<string> Sites(string list) => [.. File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#')];

    public static async Task<int> Run(string list, string to, string browser, int many, string script, string rules, bool headed)
    {
        var sites = Sites(list);
        using var chromium = await Chromium.Start(browser, 0, headed ? "--start-maximized" : "", headed);
        var next = -1;
        await Task.WhenAll(Enumerable.Range(0, many).Select(async _ =>
        {
            for (int i; (i = Interlocked.Increment(ref next)) < sites.Count;)
            {
                var tab = await chromium.New();
                await Read(tab, sites[i], i, to, script, rules);
                await chromium.Send("Target.closeTarget", new() { ["targetId"] = tab.Target });
            }
        }));
        return 0;
    }

    public static async Task Read(ITab tab, string site, int i, string to, string script, string rules)
    {
        Directory.CreateDirectory(to);
        var name = $"{i + 1:00}-{string.Concat(site.Split("://")[^1].Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')).Trim('-')}";
        name = Path.Combine(to, name.Length > 60 ? name[..60] : name);
        try
        {
            var hands = new Hands(tab, script, new Rules(rules)) { Patience = 12_000 };
            tab.Go(site);
            await hands.Settle();
            await Task.Delay(2500);
            var page = await hands.Look();
            var shown = await hands.Ask(Shown) as string ?? "";
            // A page that changes by itself is read once more, so that both saw the same.
            var again = await hands.Look();
            await File.WriteAllTextAsync(name + ".app.txt", page?.Say(tab.Id, int.MaxValue) ?? "NOTHING");
            await File.WriteAllTextAsync(name + ".first.txt", page?.Say(tab.Id, Worker.First) ?? "NOTHING");
            await File.WriteAllTextAsync(name + ".again.txt", again?.Say(tab.Id, int.MaxValue) ?? "NOTHING");
            await File.WriteAllTextAsync(name + ".shown.json", shown);
            if (Json.TryParse(await tab.Command("Page.captureScreenshot", new() { ["format"] = "jpeg", ["quality"] = 40 })) is JsonMap p) await File.WriteAllBytesAsync(name + ".jpg", Convert.FromBase64String(p.Text("data")));
            if (Json.TryParse(await tab.Command("Page.captureSnapshot", new() { ["format"] = "mhtml" })) is JsonMap m) await File.WriteAllTextAsync(name + ".mhtml", m.Text("data"));
            Console.WriteLine($"read  {site}  {tab.Url}  {page?.Lines.Count} lines");
        }
        catch (Exception e) { Console.WriteLine($"FAILED  {site}: {e.Message}"); }
    }
}
