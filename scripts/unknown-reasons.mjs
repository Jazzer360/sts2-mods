// Ranks why predictions were unknown (a `?` on screen) across the dev streams (decision #687), so a dev review takes the gaps players meet most
// first. Each play check's and enemy-turn (forecast) check's line carries its prediction's `unknown` reasons (SimState.Unmodelled over its
// branches; a hook the reader stops before is one: its UnknownStep's reason); this counts the predictions each reason made unknown, per audit,
// with the cards (play checks) it was met on. It also ranks the gap skips by reason over every audit (every stream has those), which is what
// streams from before decision #687 can show.
//   node scripts/unknown-reasons.mjs                    every stream in %USERPROFILE%\SpireQoL-dev
//   node scripts/unknown-reasons.mjs <folder or files>  those streams
//   options: --top N (rows per table, default 30), --since yyyyMMdd (streams from that day on)
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import readline from "node:readline";

const args = process.argv.slice(2);
let top = 30, since = null;
const inputs = [];
for (let i = 0; i < args.length; i++) {
  if (args[i] === "--top") top = Number(args[++i]);
  else if (args[i] === "--since") since = args[++i];
  else inputs.push(args[i]);
}
if (inputs.length === 0) inputs.push(path.join(os.homedir(), "SpireQoL-dev"));

const streams = [];
for (const input of inputs) {
  if (!fs.statSync(input).isDirectory()) { streams.push(input); continue; }
  for (const name of fs.readdirSync(input)) if (/^stream-\d{8}-\d{6}\.jsonl$/.test(name)) streams.push(path.join(input, name));
}
const kept = streams.filter(file => since == null || path.basename(file).slice(7, 15) >= since).sort();
if (kept.length === 0) { console.log("no streams found"); process.exit(0); }

// Today's skip reasons and their groups (Telemetry/SkipReasons.cs, decision #578), so a stream from before decision #577 (no group: its gaps and
// held skips are both "expected": false) is grouped as today's build groups the same reason, and a reason today's build no longer gives (fixed
// or reworded since; for "not modelled: ...", a simulator reason no longer in the mod's code) is ranked apart from the live gaps.
const repo = path.join(path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1")), "..");
const declared = new Map(); // reason text -> "gap" | "held" | "expected"
const reasonsFile = path.join(repo, "mods", "SpireQoL", "Telemetry", "SkipReasons.cs");
if (fs.existsSync(reasonsFile))
  for (const match of fs.readFileSync(reasonsFile, "utf8").matchAll(/\b(NothingToCheck|HeldBy|Gap)\("((?:[^"\\]|\\.)*)"/g))
    declared.set(match[2], match[1] === "Gap" ? "gap" : match[1] === "HeldBy" ? "held" : "expected");
let modCode = "";
function readCode(folder) {
  for (const entry of fs.readdirSync(folder, { withFileTypes: true })) {
    if (entry.isDirectory()) { if (entry.name !== "bin" && entry.name !== "obj") readCode(path.join(folder, entry.name)); }
    else if (entry.name.endsWith(".cs")) modCode += fs.readFileSync(path.join(folder, entry.name), "utf8");
  }
}
if (fs.existsSync(path.join(repo, "mods", "SpireQoL"))) readCode(path.join(repo, "mods", "SpireQoL"));

// A stream's reason is a check's name and a declared reason ("preview: ..."), the declared reason itself ("projection: ..."), or one with what it
// names after it ("state after the play: not modelled: ..."): the longest declared reason it holds that way.
function declaredOf(reason) {
  let best = null;
  for (const text of declared.keys())
    if ((reason === text || reason.endsWith(`: ${text}`) || reason.startsWith(`${text}: `) || reason.includes(`: ${text}: `)) && (best == null || text.length > best.length)) best = text;
  return best;
}
// A simulator reason (SimState.Unmodelled) today's code can still give: found in the mod's code whole, or past a name interpolated before it
// ("PunchOfJoy: ...", "Apotheosis upgrades ..."), its first 40 characters where something is interpolated after.
function stillGiven(inner) {
  if (modCode === "") return true;
  const tries = [inner, inner.replace(/^\w+: /, ""), inner.replace(/^\w+/, "")];
  return tries.some(text => text.length >= 12 && (modCode.includes(text) || modCode.includes(text.slice(0, 40))));
}
function today(reason) {
  if (declared.size === 0) return { group: null, live: true };
  const text = declaredOf(reason);
  if (text == null) return { group: null, live: false };
  const after = reason.slice(reason.indexOf(text) + text.length);
  if (text !== "not modelled" || !after.startsWith(": ")) return { group: declared.get(text), live: true };
  // A simulator reason the audits now give a reason of its own for (a count you choose: your pick, decision #578).
  const inner = after.slice(2);
  for (const [other, group] of declared) if (other !== text && (other === inner || other.endsWith(`: ${inner}`))) return { group, live: true };
  return { group: declared.get(text), live: stillGiven(inner) };
}

// One prediction is one check: a play's window posts its skips, then always its CheckDone, each line with the same reasons, so a play counts
// once, at its done line; every other audit posts one line per check (the enemy turn's: a done line, or the skip that stopped it).
const unknown = new Map();   // "audit\treason" -> { checks, cards: Map }
const checksWith = new Map(); // audit -> checks carrying reasons
const checksAll = new Map();  // audit -> checks (done or skipped, each prediction once)
const gaps = new Map();       // "audit\treason" -> skips, reasons today's build gives
const retired = new Map();    // "audit\treason" -> skips, reasons it no longer gives
const regrouped = new Map();  // today's group -> skips of streams from before decision #577 it doesn't count as gaps
// A play's `?` in a stream from before decision #687: the not-modelled reasons its other skips name.
const olderPreviews = new Map(); // reason -> { checks, cards: Map }
const preview = "preview: its outcome stopped at a cap or met something not modelled (shown with a ?)";
let playSkips = [];
let olderPreviewChecks = 0, carrying = 0;

function bump(map, key, by = 1) { map.set(key, (map.get(key) ?? 0) + by); }

for (const file of kept) {
  const lines = readline.createInterface({ input: fs.createReadStream(file), crlfDelay: Infinity });
  for await (const line of lines) {
    if (!line.includes('"kind":"check-')) continue;
    let event;
    try { event = JSON.parse(line); } catch { continue; }
    // A play's `?` preview is grouped at its done line, by what its other checks named.
    if (event.kind === "check-skipped" && !(event.audit === "play" && event.reason === preview)) {
      const now = today(event.reason);
      const group = event.group ?? (event.expected === false ? now.group ?? "gap" : "expected");
      if (group === "gap") bump(now.live ? gaps : retired, `${event.audit}\t${event.reason}`);
      else if (!event.group && event.expected === false) bump(regrouped, group);
    }
    if (event.kind === "check-skipped" && event.audit === "play") { playSkips.push(event); continue; } // its done line counts it
    if (event.audit === "play" && event.kind === "check-done") {
      // Its skips are posted at its done line's time (a done line's detail can be what didn't match, not the card).
      const own = playSkips.filter(skip => skip.t === event.t);
      let named = [...new Set(own.map(skip => /: not modelled: (.*)$/.exec(skip.reason)?.[1]).filter(reason => reason != null))];
      const previewSkip = own.find(skip => skip.reason === preview);
      if (previewSkip != null) {
        // Today's preview check gives your pick where every reason is one (ProcAudit.UnmodelledOr), and an older stream's reasons today's code no
        // longer gives make its skip one of those.
        const reasons = Array.isArray(event.unknown) ? event.unknown : named;
        const now = reasons.map(reason => today(`not modelled: ${reason}`));
        const group = reasons.length > 0 && now.every(status => status.group === "expected") ? "expected" : previewSkip.group ?? "gap";
        if (group === "gap") bump(reasons.length > 0 && now.every(status => !status.live) ? retired : gaps, `play\t${preview}`);
        else if (!previewSkip.group) bump(regrouped, group);
      }
      if (!Array.isArray(event.unknown) && previewSkip != null) {
        olderPreviewChecks++;
        // What its other checks were skipped for where none names what wasn't modelled (auto-played cards...).
        if (named.length === 0)
          named = [...new Set(own.filter(skip => skip.reason !== preview).map(skip => `(other checks: ${declaredOf(skip.reason) ?? skip.reason})`))];
        for (const reason of named.length > 0 ? named : ["(none named: a cap, or a branch after the play)"]) {
          const entry = olderPreviews.get(reason) ?? { checks: 0, cards: new Map() };
          entry.checks++;
          if (previewSkip.detail) bump(entry.cards, previewSkip.detail);
          olderPreviews.set(reason, entry);
        }
      }
      playSkips = [];
    }
    bump(checksAll, event.audit);
    if (!Array.isArray(event.unknown) || event.unknown.length === 0) continue;
    carrying++;
    bump(checksWith, event.audit);
    for (const reason of event.unknown) {
      const entry = unknown.get(`${event.audit}\t${reason}`) ?? { checks: 0, cards: new Map() };
      entry.checks++;
      if (event.audit === "play" && event.detail) bump(entry.cards, event.detail);
      unknown.set(`${event.audit}\t${reason}`, entry);
    }
  }
}

const first = path.basename(kept[0]).slice(7, 15), last = path.basename(kept[kept.length - 1]).slice(7, 15);
console.log(`${kept.length} stream(s), ${first} to ${last}`);
console.log(`checks: ${[...checksAll].map(([audit, count]) => `${audit} ${count}`).join(", ")}`);

console.log("\nWhy a prediction was unknown (each check once; a check can have several reasons):");
if (carrying === 0) console.log("  none: these streams are from before decision #687, or no checked prediction was unknown");
else {
  console.log(`  checks with a reason: ${[...checksWith].map(([audit, count]) => `${audit} ${count} of ${checksAll.get(audit)}`).join(", ")}`);
  const rows = [...unknown].sort((a, b) => b[1].checks - a[1].checks).slice(0, top);
  for (const [key, entry] of rows) {
    const [audit, reason] = key.split("\t");
    const cards = [...entry.cards].sort((a, b) => b[1] - a[1]).slice(0, 5).map(([card, count]) => `${card} ${count}`).join(", ");
    console.log(`  ${String(entry.checks).padStart(5)}  ${audit.padEnd(8)} ${reason}${cards ? `  [${cards}]` : ""}`);
  }
}

if (olderPreviewChecks > 0) {
  console.log(`\nWhy a play's preview was unknown in streams from before decision #687 (${olderPreviewChecks} plays; the not-modelled reasons its other checks named;`
    + " † today's code no longer gives it, ‡ your pick today):");
  for (const [reason, entry] of [...olderPreviews].sort((a, b) => b[1].checks - a[1].checks).slice(0, top)) {
    const cards = [...entry.cards].sort((a, b) => b[1] - a[1]).slice(0, 5).map(([card, count]) => `${card} ${count}`).join(", ");
    const now = reason.startsWith("(") ? null : today(`not modelled: ${reason}`);
    const mark = now == null ? " " : !now.live ? "†" : now.group === "expected" ? "‡" : " ";
    console.log(`  ${String(entry.checks).padStart(5)} ${mark} ${reason}${cards ? `  [${cards}]` : ""}`);
  }
}

console.log("\nGap skips by reason (every audit; each skip counted; a stream from before decision #577 grouped as today's build groups its reason):");
const gapRows = [...gaps].sort((a, b) => b[1] - a[1]).slice(0, top);
if (gapRows.length === 0) console.log("  none");
for (const [key, count] of gapRows) {
  const [audit, reason] = key.split("\t");
  console.log(`  ${String(count).padStart(5)}  ${audit.padEnd(8)} ${reason}`);
}
if (regrouped.size > 0)
  console.log(`  (not gaps today, from streams before decision #577: ${[...regrouped].map(([group, count]) => `${group} ${count}`).join(", ")})`);

if (retired.size > 0) {
  console.log("\nGap skips whose reason today's build no longer gives (fixed or reworded since; each skip counted):");
  for (const [key, count] of [...retired].sort((a, b) => b[1] - a[1]).slice(0, top)) {
    const [audit, reason] = key.split("\t");
    console.log(`  ${String(count).padStart(5)}  ${audit.padEnd(8)} ${reason}`);
  }
}
