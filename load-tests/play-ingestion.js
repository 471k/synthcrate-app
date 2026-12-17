// Play ingestion load test (risk-areas P4.1). Run on STAGING before Plays:IngestionEnabled is turned on anywhere.
// Not run by the risk-areas pass: it needs a staging host with a published track and ingestion enabled there.
//
// STAGING ONLY. Never point BASE_URL at production.
//
// Run:
//   k6 run -e BASE_URL=https://<staging-host> -e TRACK_ID=<published-track-guid> load-tests/play-ingestion.js
//
// What it measures: POST /api/v1/plays/start (no database write) and POST /api/v1/plays/complete (one row each)
// under a steady arrival rate, with the server's real token checks. Every virtual user waits the minimum listening
// time before completing, so plays are plausible; LISTEN_SECONDS shortens that only if staging lowers
// Plays:MinListenSeconds too. Requests come from few addresses, so the "plays" rate limit and the velocity rules
// will exclude many of them: that is expected, and the sweep's exclusion counts are part of the result.
//
// D60: with -e TRACK_SLUG=<the same track's slug>, each play first asks for the preview link as the player does
// (GET /api/v1/tracks/{slug}/preview, the "preview" rate limit, one presigned read per call) and starts with source
// Web. The link itself is never fetched, so the test causes no audio egress; it is never printed.

import http from "k6/http";
import { check, sleep } from "k6";
import { Rate, Trend } from "k6/metrics";
import { uuidv4 } from "https://jslib.k6.io/k6-utils/1.4.0/index.js";

const BASE_URL = __ENV.BASE_URL || "http://localhost:8081";
const TRACK_ID = __ENV.TRACK_ID;
const TRACK_SLUG = __ENV.TRACK_SLUG;
const LISTEN_SECONDS = Number(__ENV.LISTEN_SECONDS || 31);

const startErrors = new Rate("play_start_errors");
const completeErrors = new Rate("play_complete_errors");
const startDuration = new Trend("play_start_duration", true);
const completeDuration = new Trend("play_complete_duration", true);
const previewErrors = new Rate("preview_link_errors");
const previewDuration = new Trend("preview_link_duration", true);

export const options = {
  scenarios: {
    plays: {
      executor: "constant-arrival-rate",
      rate: Number(__ENV.RATE || 50),
      timeUnit: "1s",
      duration: __ENV.DURATION || "5m",
      preAllocatedVUs: 200,
      maxVUs: 2000,
    },
  },
  thresholds: {
    play_start_errors: ["rate<0.01"],
    play_complete_errors: ["rate<0.01"],
    play_start_duration: ["p(95)<200"],
    play_complete_duration: ["p(95)<300"],
    preview_link_errors: ["rate<0.01"],
    preview_link_duration: ["p(95)<200"],
  },
};

const headers = { "Content-Type": "application/json" };

export default function () {
  if (!TRACK_ID) throw new Error("Set TRACK_ID to a published track on staging.");

  if (TRACK_SLUG) {
    const preview = http.get(`${BASE_URL}/api/v1/tracks/${TRACK_SLUG}/preview`);
    previewDuration.add(preview.timings.duration);
    // 429 is the preview rate limit doing its job.
    const previewOk = check(preview, { "preview 200 or 429": (r) => r.status === 200 || r.status === 429 });
    previewErrors.add(!previewOk);
    if (preview.status !== 200) return;
  }

  const start = http.post(`${BASE_URL}/api/v1/plays/start`, JSON.stringify({ trackId: TRACK_ID, source: "Web" }), { headers });
  startDuration.add(start.timings.duration);
  // 429 is the rate limit doing its job, not a server error.
  const startOk = check(start, { "start 200 or 429": (r) => r.status === 200 || r.status === 429 });
  startErrors.add(!startOk);
  if (start.status !== 200) return;

  sleep(LISTEN_SECONDS);

  const body = JSON.stringify({ playToken: start.json("playToken"), listenedMs: LISTEN_SECONDS * 1000, clientEventId: uuidv4() });
  const complete = http.post(`${BASE_URL}/api/v1/plays/complete`, body, { headers });
  completeDuration.add(complete.timings.duration);
  completeErrors.add(!check(complete, { "complete 202 or 429": (r) => r.status === 202 || r.status === 429 }));
}
