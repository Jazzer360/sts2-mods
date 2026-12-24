// The GitHub issue a Sentry report becomes (sentry-sync.mjs): its table and its sections, within GitHub's limit for a body (65,536 characters).
//
//  - What a report is worked from gets its room first (PRIORITY): the details, the play, the simulator's start state, then the board and the logs.
//    The sections are shown in their own order (SECTIONS), whatever order their room was given in.
//  - A section told in the order things happened (the log, the fight's history, the turn's plays) loses its oldest lines, any other its end. Each says what it left out.
//  - The simulator's states are JSON to replay, so they're never cut: whole, else packed (deflate, base64, with how to unpack it), else left out with
//    a link to the event, which has it.
//  - A value longer than Sentry keeps comes in parts (core/Diagnostics/ReportParts.cs: name, name__2, name__3), put back together here.
//  - Everything from a report is data: a section is in a code fence longer than any run of backticks in it, and a value in the table is a code span
//    unless it's plain text, so no mention, link or markup in it acts.

import { deflateRawSync } from "node:zlib";

/** GitHub's limit is 65,536 characters. */
export const BODY_LIMIT = 64000;

const STATE = "state", OLDEST_FIRST = "oldest first", TEXT = "text";
const pieces = ["player", "player_powers", "relics", "orbs", "enemies", "hand"];
const shown = (key) => key.replace("_", " ");

/** Every section, in the order shown: its value in the event's extra, its title, the most it takes, and how it's cut. */
const SECTIONS = [
  { key: "details", title: "Details", most: 6000, cut: TEXT },
  { key: "stack", title: "Stack trace", most: 8000, cut: TEXT },
  { key: "turn_plays", title: "Plays this turn (tabs → result)", most: 6000, cut: OLDEST_FIRST },
  { key: "sim_state", title: "Simulator start state (JSON: replay it with tests/SpireQoL.Sim.Tests/Cases)", most: 24000, cut: STATE },
  { key: "sim_play", title: "Simulator play (JSON: the card's play at the aim it was played at, a case's \"play\")", most: 12000, cut: STATE },
  { key: "sim_state_after", title: "Simulator state after the play (JSON, read from the game)", most: 14000, cut: STATE },
  { key: "audit_window", title: "Audit window (combat history during the check)", most: 6000, cut: OLDEST_FIRST },
  ...pieces.map((key) => ({ key: "before_" + key, title: "before the play: " + shown(key), most: 5000, cut: TEXT })),
  { key: "combat", title: "combat", most: 5000, cut: TEXT },
  ...pieces.map((key) => ({ key, title: "after: " + shown(key), most: 5000, cut: TEXT })),
  { key: "combat_history", title: "Combat history (last 40 entries)", most: 5000, cut: OLDEST_FIRST },
  { key: "recent_log", title: "Recent mod log", most: 12000, cut: OLDEST_FIRST },
];

/** Which sections get their room first; the rest follow in the order shown. */
const PRIORITY = ["details", "stack", "turn_plays", "sim_state", "sim_play", "audit_window", "combat", "before_enemies", "before_hand", "before_player_powers", "recent_log"];
/** The state after a play is told by the "after" sections too, so it gets what's left. */
const LAST = ["sim_state_after"];

/** An event's extra with the values sent in parts put back together (name, name__2, ...). A part missing ends the value there. */
export function joined(extra) {
  const whole = {};
  for (const [name, value] of Object.entries(extra || {})) {
    if (/__\d+$/.test(name) && name.replace(/__\d+$/, "") in extra) continue;
    let text = value;
    for (let part = 2; typeof text === "string" && typeof extra[`${name}__${part}`] === "string"; part++) text += extra[`${name}__${part}`];
    whole[name] = text;
  }
  return whole;
}

/** A code fence no run of backticks in the text can close. */
export function fenced(text) {
  const longest = Math.max(2, ...[...text.matchAll(/`+/g)].map((run) => run[0].length));
  const fence = "`".repeat(longest + 1);
  return `${fence}\n${text}\n${fence}`;
}

/** A report's value in the table: as it is where it's plain text, else a code span on one line, its backticks and cell ends taken out. */
export function cell(value) {
  const text = String(value ?? "").replace(/[\r\n]+/g, " ");
  return /^[\p{L}\p{N} .,:+()/?-]*$/u.test(text) && !/https?:|www\./i.test(text) ? text : `\`${text.replace(/`/g, "'").replace(/\|/g, "/")}\``;
}

export const clip = (text, most) => {
  if (!text || text.length <= most) return text || "";
  return `${text.slice(0, most)}\n… (${text.length - most} more characters)`;
};

/** The newest lines of a text in the order things happened, within `most` characters; a single line longer than that keeps its end. */
export function newest(text, most) {
  if (text.length <= most) return text;
  const start = text.length - most;
  const line = text[start - 1] === "\n" ? start : text.indexOf("\n", start) + 1;
  const kept = text.slice(line > 0 && line < text.length ? line : start);
  return `… (${text.length - kept.length} earlier characters)\n${kept}`;
}

const isJson = (text) => { try { JSON.parse(text); return true; } catch { return false; } };

/** What one section shows within `room` characters, its title and fence counted; "" where there's nothing to show or no room for it. */
function section({ title, most, cut }, value, room, eventLink) {
  const head = `\n### ${title}\n\n`;
  const elsewhere = `the event in Sentry has it ([event](${eventLink}); its JSON's \`context\`)`;
  const fits = (text) => { const whole = `${head}${text}\n`; return whole.length <= room ? whole : null; };
  // Sentry's own data scrubber takes a whole value out for one word in it that looks like a password's name (Secret Weapon, Manifest Authority).
  if (value.trim() === "[Filtered]" || (cut === STATE && value.includes("[Filtered]"))) return fits("Removed by Sentry's data scrubber (a word in it looks like a password's name, as in Secret Weapon); Sentry doesn't have it either.") ?? "";
  if (cut === STATE) {
    if (!isJson(value))
      return fits(`Cut before it reached Sentry (it keeps 16 KB of a value; reports from 2.2.3 on send it in parts), so it can't be replayed. Its start:\n\n${fenced(clip(value, 2000))}`) ?? "";
    if (value.length <= most && fits(fenced(value))) return fits(fenced(value));
    const packed = deflateRawSync(Buffer.from(value, "utf8"), { level: 9 }).toString("base64");
    const unpack = "node -e \"process.stdout.write(require('zlib').inflateRawSync(Buffer.from(require('fs').readFileSync(0,'utf8'),'base64')))\"";
    return (packed.length <= most ? fits(`Packed (${value.length} characters of JSON don't fit): give the block below to \`${unpack}\` on its input.\n\n${fenced(packed)}`) : null)
      ?? fits(`Left out: ${value.length} characters of JSON don't fit in an issue, packed or not; ${elsewhere}.`) ?? "";
  }
  // The room a cut text leaves for its fence and the line saying what was cut.
  const text = (cut === OLDEST_FIRST ? newest : clip)(value, Math.min(most, room - head.length - 80));
  return room - head.length < 200 ? "" : fits(fenced(text)) ?? "";
}

export function stackTrace(event) {
  const exception = (event.entries || []).find((entry) => entry.type === "exception");
  if (!exception) return "";
  return exception.data.values.map((value) => {
    const frames = (value.stacktrace?.frames || []).slice().reverse().slice(0, 30)
      .map((frame) => `  at ${frame.module ? frame.module + "." : ""}${frame.function || "?"}${frame.filename ? ` (${frame.filename}:${frame.lineNo ?? "?"})` : ""}`);
    return `${value.type}: ${value.value}\n${frames.join("\n")}`;
  }).join("\n\n");
}

/** The issue's body. `olderThan`: the newest release, where the report is from an older version. */
export function issueBody(issue, event, { olderThan = null } = {}) {
  const tags = Object.fromEntries((event.tags || []).map((tag) => [tag.key, tag.value]));
  const values = { ...joined(event.context), stack: stackTrace(event) };
  const kind = tags.kind || "crash";
  const eventLink = event.eventID ? `${String(issue.permalink).replace(/\/$/, "")}/events/${event.eventID}/` : issue.permalink;
  let top = `<!-- sentry-issue: ${issue.id} -->\n`;
  top += `**Automatic report** from Spire QoL players (${cell(kind)}). [Sentry issue](${issue.permalink}) · [this event](${eventLink})\n\n`;
  top += `| | |\n|---|---|\n`;
  top += `| Seen | ${issue.count} times, ${issue.userCount ?? "?"} players |\n| First / last | ${issue.firstSeen} / ${issue.lastSeen} |\n`;
  top += `| Mod / game | ${cell(tags.mod_version || "?")} / ${cell(tags.game_version || "?")} |\n`;
  if (olderThan) top += `| Note | from an older version (newest release ${olderThan}): check whether it's already fixed |\n`;
  if (tags.players) top += `| Players | ${cell(tags.players)}${tags.players !== "1" ? " (multiplayer)" : ""}: ${cell(tags.characters || "?")} |\n`;
  if (tags.where) top += `| Where | ${cell(tags.where)} |\n`;
  // Other mods loaded with it (their ids): a report is explained from the game's own code, and this says what else was running.
  if (tags.other_mods) top += `| Other mods | ${cell(tags.other_mods)} |\n`;
  if (tags.audit) top += `| Audit | ${cell(tags.audit)} |\n`;
  top += `\n${kind === "mismatch" ? "A prediction didn't match what the game did." : "An exception was caught (the feature kept running or was turned off)."} Sections below are from the latest occurrence.\n`;

  const order = [...PRIORITY, ...SECTIONS.map((each) => each.key).filter((key) => !PRIORITY.includes(key) && !LAST.includes(key)), ...LAST];
  const made = {};
  let room = BODY_LIMIT - top.length;
  for (const key of order) {
    const value = values[key];
    if (!value) continue;
    made[key] = section(SECTIONS.find((each) => each.key === key), String(value), room, eventLink);
    room -= made[key].length;
  }
  return top + SECTIONS.map((each) => made[each.key] ?? "").join("");
}
