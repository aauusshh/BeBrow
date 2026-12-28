// What answers cookie notices with "no", put together from DuckDuckGo's autoconsent by shared/tools/make_answers.py.
// RULES is filled in for each page: only the rules for its site and the general ones. The page's own window gets nothing
// new to see. A notice nobody wrote a rule for is answered only when it has a button that plainly refuses.
import AutoConsent from "autoconsent/lib/web";
declare const RULES: object[];
const quiet = { lifecycle: false, rulesteps: false, detectionsteps: false, evals: false, errors: false, messages: false, waits: false };
const config = { autoAction: "optOut", isMainWorld: true, heuristicMode: "reject", logs: quiet };
// The rules are handed over when the engine asks for them. Given at once, it starts before it is ready.
const engine = new AutoConsent((m: { type: string }) => {
  if (m.type === "init") queueMicrotask(() => engine.receiveMessageCallback({ type: "initResp", config, rules: { autoconsent: RULES } } as never));
  return Promise.resolve();
});
