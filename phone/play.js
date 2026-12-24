"use strict";
/* Connects this phone with Sunshine once, and opens the game. The invite link already let it in. */
const $ = (id) => document.getElementById(id);
const GAME = "Stardew Valley";
const parts = ["wait", "pair", "ready", "problem"];
const isAtHome = location.protocol === "http:"; // the link for everywhere else is an https one
const show = (id) => { for (const part of parts) $(part).hidden = part !== id; };

// An iPhone saves the address it sees on its Home Screen and forgets the cookie there, so the address always has to be the whole invite.
try {
  if (location.pathname.startsWith("/j/")) localStorage.setItem("farmlink-door", location.pathname);
  else if (localStorage.getItem("farmlink-door")) history.replaceState(null, "", localStorage.getItem("farmlink-door"));
} catch { /* private window */ }

const month = new Date().getMonth();
const season = ["winter", "spring", "summer", "fall"][Math.floor((month + 1) % 12 / 3)];
document.body.style.setProperty("--farm", `url(farmlink/farm-${season}.png)`);

class Problem extends Error { }

async function ask(path, { method = "GET", json } = {}) {
  let answer;
  try {
    answer = await fetch(`api${path}`, { method, credentials: "include", cache: "no-store", headers: json ? { "Content-Type": "application/json" } : {}, body: json && JSON.stringify(json) });
  } catch { throw new Problem(isAtHome ? "The PC doesn't answer. Is FarmLink open there, and is this phone in the same Wi-Fi?" : "The PC doesn't answer. Is FarmLink open there? If it was closed in between, open your friend's link again."); }
  if (answer.status === 401 || answer.status === 403) throw new Problem("This invite is no longer valid. Ask your friend for a new one.");
  if (answer.status >= 520 || answer.status === 502) throw new Problem("The PC doesn't answer. Is FarmLink open there? If it was closed in between, open your friend's link again.");
  if (!answer.ok) throw new Problem(path.startsWith("/host") || path.startsWith("/apps")
    ? "Sunshine doesn't answer on the PC. Open FarmLink there. It says what is missing."
    : `The PC answered with an error (${answer.status}).`);
  return answer;
}

/** Some answers come in lines, the later ones when there is news. */
async function* lines(answer) {
  const reader = answer.body.getReader(), decoder = new TextDecoder();
  let rest = "";
  for (; ;) {
    const { done, value } = await reader.read();
    rest += done ? "" : decoder.decode(value, { stream: true });
    const found = rest.split("\n");
    rest = done ? "" : found.pop();
    for (const line of found) if (line.trim()) yield JSON.parse(line);
    if (done) return;
  }
}

const pause = (seconds) => new Promise((done) => setTimeout(done, seconds * 1000));

/** Sunshine keeps a number for 5 minutes and refuses new ones in that time. FarmLink shows the same number again after a reload, but it can't after a restart. */
async function pair(id) {
  for (const end = Date.now() + 330_000; Date.now() < end; await pause(4)) {
    const begun = Date.now();
    let number;
    try {
      for await (const news of lines(await ask("/pair", { method: "POST", json: { host_id: id } }))) {
        if (news.Pin) number = setTimeout(() => { $("pin").textContent = news.Pin; show("pair"); }, 4000); // FarmLink usually types it by itself before that
        else if (news.Paired) return;
        else if (Date.now() - begun > 5000) throw new Problem("The number didn't fit, or nobody typed it in time.");
      }
    } catch (error) {
      if (error instanceof Problem) throw error; // anything else is a phone that slept, so go on
    } finally { clearTimeout(number); }
    $("note").textContent = "The PC is still waiting for an older number. You get a new one here by itself, in 5 minutes at the latest. Please leave this page open.";
    show("wait");
    const { host } = await (await ask(`/host?host_id=${id}`)).json();
    if (host.paired === "Paired") return;
  }
  throw new Problem("The PC is still waiting for an older number. Restart the PC, then try again.");
}

async function begin() {
  $("note").textContent = "One moment...";
  show("wait");
  try {
    await ask("/authenticate");
    let id = null;
    for await (const news of lines(await ask("/hosts"))) { id = news.hosts?.[0]?.host_id ?? id; break; }
    const { host } = await (id === null
      ? ask("/host", { method: "POST", json: { address: "127.0.0.1", http_port: null } })
      : ask(`/host?host_id=${id}`)).then((answer) => answer.json());
    if (host.server_state === null) throw new Problem("Sunshine isn't running on the PC. Open FarmLink there. It says what is missing.");
    if (host.paired !== "Paired") await pair(host.host_id);
    const { apps } = await (await ask(`/apps?host_id=${host.host_id}`)).json();
    const game = apps.find((app) => app.title === GAME);
    if (!game) throw new Problem(`Sunshine doesn't know ${GAME} yet. Click "Set up" in FarmLink on the PC.`);
    remember();
    $("go").href = `stream.html?hostId=${host.host_id}&appId=${game.app_id}`;
    $("home-tip").hidden = !isAtHome || Boolean(document.documentElement.requestFullscreen) || navigator.standalone === true;
    show("ready");
  } catch (error) {
    $("why").textContent = error instanceof Problem ? error.message : `Something unexpected happened: ${error?.message ?? error}`;
    show("problem");
  }
}

/** What Moonlight Web should use for the stream, unless somebody changed it on its own page. */
function remember() {
  try {
    const old = JSON.parse(localStorage.getItem("mlSettings")) ?? {};
    localStorage.setItem("mlSettings", JSON.stringify({
      videoSize: "custom", videoSizeCustom: { width: 1920, height: 1080 }, fps: 60, bitrate: 15000, videoCodec: "h264", ...old,
      controllerConfig: { invertAB: false, invertXY: false, sendIntervalOverride: null },
    }));
  } catch { /* private window */ }
}

$("again").addEventListener("click", begin);
begin();
