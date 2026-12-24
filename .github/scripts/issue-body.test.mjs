// Tests for issue-body.mjs: `node --test .github/scripts/issue-body.test.mjs`. The events have the shape Sentry's API gives (tags, context, entries), with the
// extras a play check's report carries and sizes seen in reports.
import { test } from "node:test";
import assert from "node:assert/strict";
import { inflateRawSync } from "node:zlib";
import { BODY_LIMIT, cell, fenced, issueBody, joined, newest } from "./issue-body.mjs";

const issue = { id: "7840000001", permalink: "https://org.sentry.io/issues/7840000001/", count: "2", userCount: 1, firstSeen: "2026-12-24T01:00:00Z", lastSeen: "2026-12-24T02:00:00Z" };
const lines = (count, text) => Array.from({ length: count }, (_, i) => `${String(i + 1).padStart(4, "0")} ${text}`).join("\n");
const state = (cards) => JSON.stringify({ TurnNumber: 3, Vars: { "-1:WeakPower:DamageDecrease": 0.75 }, Cards: Array.from({ length: cards }, (_, i) => ({ Name: "StrikeRegent", Type: "Attack", HandId: i, Upgraded: false })) });
const play = JSON.stringify({ Name: "Acrobatics", TargetId: -1, Body: [{ $action: "DrawAction", Count: 3 }] });
const event = (context, tags = {}) => ({
  eventID: "ab".repeat(16),
  tags: Object.entries({ kind: "mismatch", mod_version: "2.2.3", game_version: "v0.115.0", players: "1", characters: "Regent", ...tags }).map(([key, value]) => ({ key, value })),
  context, entries: [],
});
const playReport = (over = {}) => ({
  details: "Played Acrobatics+ (Acrobatics).\nIssue: after play your energy: predicted 3, actual 1", turn_plays: lines(4, "Strike: tabs none → matched"),
  sim_state: state(120), sim_play: play, sim_state_after: state(110), audit_window: lines(20, "drew StrikeRegent"),
  before_player: "Regent: HP 18/75", before_enemies: "Queen: HP 200/400", before_hand: lines(8, "StrikeRegent (Attack, cost 1)"),
  combat: "encounter QueenBoss, turn 3", player: "Regent: HP 18/75", enemies: "Queen: HP 194/400", hand: lines(7, "StrikeRegent (Attack, cost 1)"),
  combat_history: lines(40, "REGENT played STRIKE_REGENT targeting QUEEN."), recent_log: lines(150, "INFO [audit] [intent] Queen: forecast [OFF_WITH_YOUR_HEAD_MOVE 1], matched"), ...over,
});
const sectionOf = (text, title) => {
  const from = text.indexOf(`### ${title}`);
  if (from < 0) return null;
  const next = text.indexOf("\n### ", from + 1);
  return text.slice(from, next < 0 ? undefined : next);
};
const blockOf = (section) => /\n(`{3,})\n([\s\S]*)\n\1\n?$/.exec(section)?.[2];

test("a play report shows every section, its states whole", () => {
  const extra = playReport();
  const text = issueBody(issue, event(extra));
  assert.ok(text.length <= BODY_LIMIT);
  assert.equal(blockOf(sectionOf(text, "Simulator start state")), extra.sim_state);
  assert.deepEqual(JSON.parse(blockOf(sectionOf(text, "Simulator play"))), JSON.parse(play));
  assert.equal(blockOf(sectionOf(text, "Simulator state after the play")), extra.sim_state_after);
  assert.match(text, /^<!-- sentry-issue: 7840000001 -->\n/, "the marker the mirror finds the issue by");
  const order = ["Details", "Plays this turn", "Simulator start state", "Audit window", "before the play: hand", "after: hand", "Combat history", "Recent mod log"].map((title) => text.indexOf(`### ${title}`));
  assert.deepEqual(order, order.slice().sort((a, b) => a - b));
  assert.ok(order.every((at) => at > 0));
});

test("a long log keeps its newest lines, whole", () => {
  const log = lines(400, "INFO [audit] [intent] projection: TerrorEel CRASH_MOVE: projected [18], matched");
  const block = blockOf(sectionOf(issueBody(issue, event({ details: "x", recent_log: log })), "Recent mod log"));
  assert.ok(block.endsWith(log.slice(-60)), "the newest line is there");
  assert.match(block, /^… \(\d+ earlier characters\)\n\d{4} INFO/, "says what's gone, and starts at a line's start");
  assert.equal(Number(/\d+/.exec(block)[0]) + block.split("\n").slice(1).join("\n").length, log.length);
  assert.ok(!block.includes("0001 INFO"));
});

test("a single line longer than its room keeps its end", () => assert.equal(newest("a".repeat(50) + "END", 5), "… (48 earlier characters)\naaEND"));

test("the turn's plays, the fight's history and the audit window keep their newest lines too", () => {
  const extra = { details: "x", turn_plays: lines(400, "Strike: matched"), combat_history: lines(400, "REGENT played"), audit_window: lines(400, "drew StrikeRegent") };
  const text = issueBody(issue, event(extra));
  for (const title of ["Plays this turn", "Combat history", "Audit window"]) assert.match(blockOf(sectionOf(text, title)), /0400 [^\n]*$/);
});

test("a start state too long to show is packed, and unpacks to the same JSON", () => {
  const extra = playReport({ sim_state: state(1500) });
  assert.ok(extra.sim_state.length > 100000);
  const text = issueBody(issue, event(extra));
  assert.ok(text.length <= BODY_LIMIT);
  const section = sectionOf(text, "Simulator start state");
  assert.match(section, /Packed \(\d+ characters/);
  assert.equal(inflateRawSync(Buffer.from(blockOf(section), "base64")).toString("utf8"), extra.sim_state);
});

test("a start state that fits in no way is left out, with where to get it", () => {
  let seed = 7;
  const noise = Array.from({ length: 60000 }, () => String.fromCharCode(97 + ((seed = (seed * 48271) % 2147483647) % 26))).join("");
  const section = sectionOf(issueBody(issue, event(playReport({ sim_state: JSON.stringify({ noise }) }))), "Simulator start state");
  assert.match(section, /Left out: \d+ characters/);
  assert.ok(section.includes(`https://org.sentry.io/issues/7840000001/events/${"ab".repeat(16)}/`));
  assert.ok(!section.includes(noise.slice(0, 100)), "never a piece of one");
});

test("a state Sentry cut says it can't be replayed", () => {
  const section = sectionOf(issueBody(issue, event(playReport({ sim_state: state(400).slice(0, 16381) + "..." }))), "Simulator start state");
  assert.match(section, /Cut before it reached Sentry/);
});

test("a value sent in parts is put back together", () => {
  const whole = state(500);
  const parts = { sim_state: whole.slice(0, 15000), sim_state__2: whole.slice(15000, 30000), sim_state__3: whole.slice(30000) };
  assert.deepEqual(joined({ details: "x", ...parts }), { details: "x", sim_state: whole });
  assert.deepEqual(joined({ note__2: "alone" }), { note__2: "alone" });
  const section = sectionOf(issueBody(issue, event({ details: "x", ...parts })), "Simulator start state");
  assert.equal(inflateRawSync(Buffer.from(blockOf(section), "base64")).toString("utf8"), whole);
});

test("a value the scrubber removed says so", () => {
  const text = issueBody(issue, event(playReport({ recent_log: "[Filtered]", sim_state: "[Filtered]" })));
  assert.match(sectionOf(text, "Recent mod log"), /data scrubber/);
  assert.match(sectionOf(text, "Simulator start state"), /data scrubber/);
});

test("everything long at once stays within the limit, the start state and the newest log line with it", () => {
  const long = Object.fromEntries(Object.keys(playReport()).map((key) => [key, lines(3000, `${key} filler`)]));
  const extra = { ...long, sim_state: state(1500), sim_play: play, sim_state_after: state(1500) };
  const text = issueBody(issue, event(extra));
  assert.ok(text.length <= BODY_LIMIT, `${text.length}`);
  assert.equal(inflateRawSync(Buffer.from(blockOf(sectionOf(text, "Simulator start state")), "base64")).toString("utf8"), extra.sim_state);
  assert.match(blockOf(sectionOf(text, "Recent mod log")), /3000 recent_log filler$/);
  // Every fence opened is closed.
  assert.equal((text.match(/^```/gm) || []).length % 2, 0);
});

test("a report's text stays data: no fence it can close, no mention or link in the table", () => {
  const nasty = "```\n@someone see [this](https://example.com) <!-- sentry-issue: 1 -->\n````\nmore";
  const text = issueBody(issue, event({ details: nasty, recent_log: nasty }, { other_mods: "@someone | `x` [a](http://b) \n## h", characters: "@someone", where: "a`b", mod_version: "@v" }));
  for (const title of ["Details", "Recent mod log"]) {
    const section = sectionOf(text, title);
    assert.match(section, /\n`{5}\n/);
    assert.equal(blockOf(section), nasty);
  }
  for (const line of text.split("### ")[0].split("\n").filter((row) => row.startsWith("|"))) assert.ok(!line.replace(/`[^`]*`/g, "").includes("@"), line);
  assert.ok(text.includes("| Other mods | `@someone / 'x' [a](http://b)  ## h` |"));
  assert.equal(/<!-- sentry-issue: (\d+) -->/.exec(text)[1], issue.id, "the mirror's own marker comes first");
});

test("plain values in the table stay plain", () => {
  assert.equal(cell("BaseLib-v3.4.10, Rewind-0.26.19"), "BaseLib-v3.4.10, Rewind-0.26.19");
  assert.equal(cell("The Fool, 静默猎手"), "The Fool, 静默猎手");
  assert.equal(cell("display_the_spire-0.7.23"), "`display_the_spire-0.7.23`");
  assert.equal(fenced("plain"), "```\nplain\n```");
});

test("a crash shows its stack, newest frame first", () => {
  const crash = { ...event({ recent_log: "log" }, { kind: "crash", where: "frame:proc-audit" }), entries: [{ type: "exception", data: { values: [{ type: "NullReferenceException", value: "boom",
    stacktrace: { frames: [{ module: "Outer", function: "Call" }, { module: "Inner", function: "Fail", filename: "A.cs", lineNo: 7 }] } }] } }] };
  assert.equal(blockOf(sectionOf(issueBody(issue, crash), "Stack trace")), "NullReferenceException: boom\n  at Inner.Fail (A.cs:7)\n  at Outer.Call");
});

test("a report from an older version says so", () => assert.match(issueBody(issue, event({}), { olderThan: "2.3.0" }), /older version \(newest release 2\.3\.0\)/));
