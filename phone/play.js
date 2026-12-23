"use strict";
/* Signs in to Moonlight Web on the PC, connects it with Sunshine once, and opens the game. */
const $ = (id) => document.getElementById(id);
const GAME = "Stardew Valley";
const parts = ["wait", "login", "pair", "ready", "problem"];
const show = (id) => { for (const part of parts) $(part).hidden = part !== id; };

const month = new Date().getMonth();
const season = ["winter", "spring", "summer", "fall"][Math.floor((month + 1) % 12 / 3)];
document.body.style.setProperty("--farm", `url(farmlink/farm-${season}.png)`);

class Problem extends Error { }

async function ask(path, { method = "GET", json } = {}) {
  let answer;
  try {
    answer = await fetch(`api${path}`, { method, credentials: "include", cache: "no-store", headers: json ? { "Content-Type": "application/json" } : {}, body: json && JSON.stringify(json) });
  } catch { throw new Problem("The PC doesn't answer. Is FarmLink open there, and is this phone in the same Wi-Fi?"); }
  if (answer.status === 401) { show("login"); throw null; }
  if (!answer.ok) throw new Problem(path.startsWith("/host") || path.startsWith("/apps")
    ? "Sunshine doesn't answer on the PC. Open FarmLink there and look at step 1."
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

async function pair(id) {
  show("pair");
  for await (const news of lines(await ask("/pair", { method: "POST", json: { host_id: id } }))) {
    if (news.Pin) $("pin").textContent = news.Pin;
    else if (news.Paired) return;
    else throw new Problem("The number didn't fit, or nobody typed it in time.");
  }
  throw new Problem("The connection broke off.");
}

async function begin() {
  show("wait");
  try {
    await ask("/authenticate");
    let id = null;
    for await (const news of lines(await ask("/hosts"))) { id = news.hosts?.[0]?.host_id ?? id; break; }
    const { host } = await (id === null
      ? ask("/host", { method: "POST", json: { address: "127.0.0.1", http_port: null } })
      : ask(`/host?host_id=${id}`)).then((answer) => answer.json());
    if (host.server_state === null) throw new Problem("Sunshine isn't running on the PC. Open FarmLink there and look at step 1.");
    if (host.paired !== "Paired") await pair(host.host_id);
    const { apps } = await (await ask(`/apps?host_id=${host.host_id}`)).json();
    const game = apps.find((app) => app.title === GAME);
    if (!game) throw new Problem(`Sunshine doesn't know ${GAME} yet. Click "Set up" in FarmLink on the PC.`);
    remember();
    $("go").href = `stream.html?hostId=${host.host_id}&appId=${game.app_id}`;
    $("home-tip").hidden = Boolean(document.documentElement.requestFullscreen) || navigator.standalone === true;
    show("ready");
  } catch (error) {
    if (error === null) return; // the login is showing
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

$("login").addEventListener("submit", async (event) => {
  event.preventDefault();
  const form = event.target, wrong = form.querySelector(".wrong");
  wrong.textContent = "";
  try {
    const answer = await fetch("api/login", { method: "POST", credentials: "include", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ name: form.name.value.trim(), password: form.password.value }) });
    if (answer.ok) { form.password.value = ""; begin(); } else wrong.textContent = "That name and password don't belong together.";
  } catch { wrong.textContent = "The PC doesn't answer."; }
});
$("again").addEventListener("click", begin);
begin();
