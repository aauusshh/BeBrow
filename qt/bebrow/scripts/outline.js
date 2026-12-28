// The headings of the page, or a jump to one of them.
((to) => {
  const all = [...document.querySelectorAll("h1,h2,h3,h4,h5,h6,[role=heading]")].filter((h) => h.innerText?.trim() && h.checkVisibility());
  if (to < 0) return all.slice(0, 200).map((h) => [+(h.getAttribute("aria-level") ?? h.localName[1]) || 2, h.innerText.trim().replace(/\s+/g, " ").slice(0, 120)]);
  const h = all[to];
  if (!h) return false;
  if (!h.hasAttribute("tabindex")) h.setAttribute("tabindex", "-1");
  h.scrollIntoView({ block: "start" });
  h.focus({ preventScroll: true });
  return true;
})(TO)
