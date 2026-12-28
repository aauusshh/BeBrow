// What answers cookie notices with "no", put together from DuckDuckGo's autoconsent by shared/tools/make_answers.py.
// RULES is filled in for each page: only the rules for its site and the general ones. The page's own window gets nothing
// new to see. A notice nobody wrote a rule for is answered only when it has a button that plainly refuses, and only when the
// box asks for nothing else: many a newsletter, survey or offer mentions cookies too, and has a "Decline" of its own.
import AutoConsent from "autoconsent/lib/web";
import { AutoConsentHeuristicCMP } from "autoconsent/lib/cmps/base";
declare const RULES: object[];
const about = /cookie|クッキー|informasjonskaps|evästei|küpsis|kolačić|slapuk|sīkdat|çerez/i;
const else_ = /newsletter|subscri|abonn|abonnier|sign.?up|register|registrier|account|konto|basket|\bcart\b|\border (?:now|them|it)\b|purchase|\bbuy\b|invit|friend|member|trial|terms of|terms and|nutzungsbeding|e-?mail|survey|umfrage|notification|benachrichtig|discount|rabatt|coupon|gutschein|\d ?%|years old|over 18|are you|download|install|delete|password|passwort/i;
const own = AutoConsentHeuristicCMP.prototype, look = own.detectCmp;
own.detectCmp = async function (this: AutoConsentHeuristicCMP) {
  await look.call(this);
  this.popups = this.popups.filter((p) => about.test(p.text) && !else_.test(p.text) && !p.element.querySelector("input:not([type=checkbox],[type=radio],[type=button],[type=submit],[type=hidden]),textarea,select"));
  return this.popups.length > 0;
};
const quiet = { lifecycle: false, rulesteps: false, detectionsteps: false, evals: false, errors: false, messages: false, waits: false };
const config = { autoAction: "optOut", isMainWorld: true, heuristicMode: "reject", logs: quiet };
// The rules are handed over when the engine asks for them. Given at once, it starts before it is ready.
const engine = new AutoConsent((m: { type: string }) => {
  if (m.type === "init") queueMicrotask(() => engine.receiveMessageCallback({ type: "initResp", config, rules: { autoconsent: RULES } } as never));
  return Promise.resolve();
});
