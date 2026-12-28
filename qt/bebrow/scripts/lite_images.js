// Lite mode: shows what a large picture would cost and loads it when asked.
(() => {
  if (!window.__bebrow || window.__bebrow.lite) return;
  const waiting = new Map(); // address -> pictures using it
  const same = (img, url) => img.currentSrc === url || img.src === url;
  const find = (url) => [...document.images].filter((i) => same(i, url));
  const reload = (img) => { const s = img.srcset, u = img.src; img.srcset = ""; img.src = ""; if (s) img.srcset = s; img.src = u; };
  window.__bebrow.style("lite", `
    .bebrow-picture{display:inline-flex!important;align-items:center;justify-content:center;gap:.5em;box-sizing:border-box;
      min-width:120px;min-height:44px;max-width:100%;padding:8px 14px;border:1px dashed #8a948d;border-radius:8px;background:#7f8c8522;
      color:inherit;font:500 13px system-ui,sans-serif;cursor:pointer}
    .bebrow-picture:hover{background:#7f8c8544}`);
  window.__bebrow.lite = {
    allow(url) { find(url).forEach(reload); },
    hold(url, label) {
      for (const img of find(url)) {
        if (img.previousElementSibling?.classList.contains("bebrow-picture")) continue;
        const box = document.createElement("button");
        box.type = "button";
        box.className = "bebrow-picture";
        const r = img.getBoundingClientRect();
        const w = +img.getAttribute("width") || r.width, h = +img.getAttribute("height") || r.height;
        if (w > 40) box.style.width = w + "px";
        if (h > 40) box.style.height = Math.min(h, 220) + "px";
        box.textContent = `Show picture (${label})`;
        box.title = img.alt || url;
        box.addEventListener("click", (e) => {
          if (!e.isTrusted) return;
          e.preventDefault(); e.stopPropagation();
          img.style.removeProperty("display"); box.remove();
          console.debug("BEBROW_TOKEN" + url);
        }, true);
        img.style.setProperty("display", "none", "important");
        img.before(box);
      }
    },
  };
})();
