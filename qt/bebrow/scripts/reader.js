// Turns the page into its article, in place. Reloading brings the page back.
(() => {
  const article = new Readability(document.cloneNode(true)).parse();
  if (!article || !article.textContent || article.textContent.trim().length < 200) return "no-article";
  const parsed = new DOMParser().parseFromString(article.content, "text/html");
  for (const el of parsed.querySelectorAll("script,style,iframe,object,embed,canvas,form,input,button,link,meta")) el.remove();
  for (const el of parsed.querySelectorAll("*"))
    for (const a of [...el.attributes])
      if (a.name.startsWith("on") || a.name === "style" || a.name === "class" || (/^(href|src)$/.test(a.name) && /^\s*javascript:/i.test(a.value)))
        el.removeAttribute(a.name);
  window.stop();
  const minutes = Math.max(1, Math.round(article.textContent.split(/\s+/).length / 230));
  const main = document.createElement("main");
  const h1 = document.createElement("h1"); h1.textContent = article.title || document.title;
  const by = document.createElement("p"); by.className = "by";
  by.textContent = [article.byline, article.siteName, `${minutes} min read`].filter(Boolean).join("  ·  ");
  main.append(h1, by, ...parsed.body.childNodes);
  const body = document.createElement("body"); body.append(main);
  for (const el of document.querySelectorAll("style,link[rel~=stylesheet]")) el.remove();
  for (const n of [...document.documentElement.attributes]) if (n.name !== "lang" && n.name !== "dir") document.documentElement.removeAttribute(n.name);
  document.body.replaceWith(body);
  document.adoptedStyleSheets = [];
  const sheet = new CSSStyleSheet();
  sheet.replaceSync(`
    :root{color-scheme:light dark;--bg:#fbfbf8;--ink:#20241f;--soft:#667068;--line:#dfe3dc;--link:#25694b}
    @media (prefers-color-scheme:dark){:root{--bg:#171a18;--ink:#dde2dc;--soft:#98a39b;--line:#2e3431;--link:#7fd0a8}}
    html,body{background:var(--bg);margin:0} main{max-width:42rem;margin:0 auto;padding:3.5rem 1.5rem 8rem;color:var(--ink);
      font:1.17rem/1.7 Charter,"Iowan Old Style",Georgia,Cambria,serif;overflow-wrap:break-word}
    h1{font-size:2rem;line-height:1.22;margin:0 0 .5rem} h2,h3{line-height:1.3;margin:2.2rem 0 .6rem}
    .by{color:var(--soft);font:.9rem system-ui,sans-serif;margin:0 0 2.2rem;padding-bottom:1.2rem;border-bottom:1px solid var(--line)}
    a{color:var(--link)} img,video,svg{max-width:100%;height:auto;border-radius:6px} pre{overflow:auto;padding:1rem;border:1px solid var(--line);border-radius:8px;font-size:.9rem}
    blockquote{margin:1.5rem 0;padding-left:1.2rem;border-left:3px solid var(--line);color:var(--soft)} table{border-collapse:collapse;display:block;overflow-x:auto} td,th{border:1px solid var(--line);padding:.4rem .6rem}`);
  document.adoptedStyleSheets = [sheet];
  scrollTo(0, 0);
  return "ok";
})();
