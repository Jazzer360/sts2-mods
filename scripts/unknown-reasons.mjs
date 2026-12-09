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

// One prediction is one check: a play's window posts its skips, then always its CheckDone, each line with the same reasons, so a play counts
// once, at its done line; every other audit posts one line per check (the enemy turn's: a done line, or the skip that stopped it).
const unknown = new Map();   // "audit\treason" -> { checks, cards: Map }
const checksWith = new Map(); // audit -> checks carrying reasons
const checksAll = new Map();  // audit -> checks (done or skipped, each prediction once)
const gaps = new Map();       // "audit\treason" -> skips
let carrying = 0;

function bump(map, key, by = 1) { map.set(key, (map.get(key) ?? 0) + by); }

for (const file of kept) {
  const lines = readline.createInterface({ input: fs.createReadStream(file), crlfDelay: Infinity });
  for await (const line of lines) {
    if (!line.includes('"kind":"check-')) continue;
    let event;
    try { event = JSON.parse(line); } catch { continue; }
    // A stream from before decision #577 has no group: its gaps and held skips are both "expected": false.
    if (event.kind === "check-skipped" && (event.group ? event.group === "gap" : event.expected === false)) bump(gaps, `${event.audit}\t${event.reason}`);
    if (event.kind === "check-skipped" && event.audit === "play") continue; // its done line counts it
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

console.log("\nGap skips by reason (every audit; each skip counted; streams from before decision #577 count their held skips here too):");
const gapRows = [...gaps].sort((a, b) => b[1] - a[1]).slice(0, top);
if (gapRows.length === 0) console.log("  none");
for (const [key, count] of gapRows) {
  const [audit, reason] = key.split("\t");
  console.log(`  ${String(count).padStart(5)}  ${audit.padEnd(8)} ${reason}`);
}
