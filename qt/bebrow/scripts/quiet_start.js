// Runs in the page's own world. A page may not make a sound before someone has clicked or typed in it.
// Silent video is left alone, and the page is told in the usual way, so its own fallback works.
(() => {
  const media = HTMLMediaElement.prototype;
  const tooSoon = (el) => !navigator.userActivation.hasBeenActive && !el.muted && el.volume > 0;
  const play = media.play;
  media.play = function () {
    if (tooSoon(this)) return Promise.reject(new DOMException("play() needs a click first", "NotAllowedError"));
    return play.apply(this, arguments);
  };
  addEventListener("play", (e) => { if (e.target instanceof HTMLMediaElement && tooSoon(e.target)) e.target.pause(); }, true);
})();
