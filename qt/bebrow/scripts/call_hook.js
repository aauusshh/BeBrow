// Runs in the page's own world, because only there can a call be noticed.
// It counts open connections and changes nothing about them.
(() => {
  const Real = window.RTCPeerConnection;
  if (!Real) return;
  const say = (name) => dispatchEvent(new Event(name));
  window.RTCPeerConnection = new Proxy(Real, {
    construct(target, args, self) {
      const pc = Reflect.construct(target, args, self);
      let open = false;
      const update = () => {
        const now = pc.connectionState === "connected";
        if (now !== open) { open = now; say(now ? "__bebrow_call_open" : "__bebrow_call_closed"); }
      };
      pc.addEventListener("connectionstatechange", update);
      const close = pc.close;
      pc.close = function () { const r = close.apply(this, arguments); if (open) { open = false; say("__bebrow_call_closed"); } return r; };
      return pc;
    },
  });
})();
