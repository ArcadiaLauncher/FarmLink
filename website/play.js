"use strict";
/* The friend's page. FarmLink on the PC leaves locked notes in a free mailbox (ntfy.sh). The key is behind the '#' of this page's address, which no server ever gets.
   The mailbox takes nothing from web pages, so the friend's question and the Xbox's number go straight to FarmLink's door, locked in the same way. */
const $ = (id) => document.getElementById(id);
const OLD = 65 * 60; // seconds; the PC writes at least every 30 minutes
const isTest = ["localhost", "127.0.0.1"].includes(location.hostname);
const BOX = (isTest && new URLSearchParams(location.search).get("box")) || "https://ntfy.sh";
const utf8 = new TextEncoder(), text = new TextDecoder();
const now = () => Math.floor(Date.now() / 1000);

document.documentElement.classList.add(["winter", "spring", "summer", "fall"][Math.floor((new Date().getMonth() + 1) % 12 / 3)]);

// A page on the Home Screen can lose what is behind the '#'.
let key = location.hash.slice(1);
try {
  if (/^[a-z2-9]{26}$/.test(key)) localStorage.setItem("farmlink-friend", key);
  else key = localStorage.getItem("farmlink-friend") ?? "";
} catch { /* private window */ }

let page = "choose", pc = null, asked = 0, sent = 0, failed = "", secrets;

async function secret(use) {
  const main = await crypto.subtle.importKey("raw", utf8.encode(key), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  return new Uint8Array(await crypto.subtle.sign("HMAC", main, utf8.encode(use)));
}
const name = async (side) => `${BOX}/fl${[...(await secret(`box ${side}`)).slice(0, 20)].map((part) => part.toString(16).padStart(2, "0")).join("")}`;

async function prepare() {
  return {
    lock: await crypto.subtle.importKey("raw", await secret("lock"), "AES-CBC", false, ["encrypt", "decrypt"]),
    sign: await crypto.subtle.importKey("raw", await secret("sign"), { name: "HMAC", hash: "SHA-256" }, false, ["sign", "verify"]),
    pc: await name("pc"),
  };
}

async function unlock(message) {
  try {
    const all = Uint8Array.from(atob(message), (letter) => letter.charCodeAt(0)), locked = all.slice(0, -32);
    if (!await crypto.subtle.verify("HMAC", secrets.sign, all.slice(-32), locked)) return null;
    return JSON.parse(text.decode(await crypto.subtle.decrypt({ name: "AES-CBC", iv: locked.slice(0, 16) }, secrets.lock, locked.slice(16))));
  } catch { return null; }
}

async function send(note) {
  const iv = crypto.getRandomValues(new Uint8Array(16));
  const body = new Uint8Array(await crypto.subtle.encrypt({ name: "AES-CBC", iv }, secrets.lock, utf8.encode(JSON.stringify({ at: now(), ...note }))));
  const locked = new Uint8Array([...iv, ...body]), sign = new Uint8Array(await crypto.subtle.sign("HMAC", secrets.sign, locked));
  const answer = await fetch(pc.door, { method: "POST", body: btoa(String.fromCharCode(...locked, ...sign)) });
  if (!answer.ok) throw new Error(`${answer.status}`);
}

const say = (title, about) => { $("title").textContent = title; $("about").textContent = about; };

function draw() {
  const takesPin = pc?.takesPin && pc.door;
  const isFresh = pc && now() - pc.at < OLD, isOpen = isFresh && pc.open, waits = isFresh && pc.waits, isAsking = now() - asked < 180;
  if (isOpen) say("The farm is ready!", "Your friend's FarmLink is open.");
  else if (waits && pc.later && asked) say("Not right now", "Your friend saw your question, but can't play at the moment.");
  else if (waits && isAsking) say("Your friend was asked", "This page goes on by itself as soon as they say yes.");
  else if (waits) say("Want to play?", "Your friend's PC is on. Ask them to open the farm.");
  else say("Your friend isn't there yet", "FarmLink isn't open on their PC. This page goes on by itself when it is.");
  $("ring").hidden = !waits || !pc.door || (isAsking && !pc.later);
  for (const id of ["choose", "phone", "xbox"]) $(id).hidden = page !== id; // the first steps also work before the farm is open

  const link = !isOpen ? "" : isTest || /^https:\/\/[a-z0-9-]+\.trycloudflare\.com\/j\/[a-z2-9]+$/.test(pc.phone) ? pc.phone : "";
  $("phone-go").hidden = !link;
  if (link) $("phone-go").href = link;
  $("phone-about").textContent = link ? "Turn the phone sideways. You get buttons on the screen, and you can touch things in the game."
    : isOpen && !pc.hasPhone ? "Your friend has to switch this on first: in FarmLink, at \"On a phone\", they click \"Get it\". Then they do the same at \"Invite\"." : isOpen ? "The way to the farm is opening. A few seconds..." : "The button to play comes here as soon as the farm is open.";
  if (!isOpen || !pc.xbox) {
    $("address").textContent = "Show the address";
    $("address").disabled = true;
    $("address-about").textContent = isOpen && !pc.canXbox ? "Your friend's router doesn't open the way by itself. In FarmLink, at \"Invite\", there are a few more steps for them." : "The way to the farm isn't open yet. The address comes by itself.";
  } else if ($("address").disabled) {
    $("address").disabled = false;
    $("address-about").textContent = "It's your friend's home address on the internet, so don't show it in a stream or a picture.";
  } else if ($("address").dataset.shown) $("address").textContent = pc.xbox;
  const answer = sent && pc?.pin?.at === sent ? pc.pin : null, button = $("pin-form").querySelector("button");
  $("pin-form").hidden = !isOpen || !takesPin || Boolean(answer?.isRight);
  if (answer) button.disabled = false;
  const about = !isOpen ? "You can type it here as soon as the farm is open."
    : !takesPin ? "Tell the number to your friend, who types it in FarmLink."
    : answer?.isRight ? "Connected! Now start Stardew Valley in Moonlight."
    : answer ? "That number didn't fit. Choose the PC again in Moonlight and type the new one." : button.disabled ? "Connecting. This takes a few seconds..." : failed;
  if ($("pin-about").textContent !== about) $("pin-about").textContent = about; // else a screen reader says it again
}

async function take(news) {
  const note = news.event === "message" ? await unlock(news.message) : null;
  if (note && (!pc || note.at >= pc.at)) pc = note;
  draw();
}

function open(what) {
  page = what;
  draw();
  scrollTo({ top: 0, behavior: "smooth" });
}

$("on-phone").addEventListener("click", () => open("phone"));
$("on-xbox").addEventListener("click", () => open("xbox"));
for (const back of document.querySelectorAll(".back")) back.addEventListener("click", () => open("choose"));
$("address").addEventListener("click", () => { $("address").dataset.shown = "yes"; draw(); });
$("ring").addEventListener("click", async () => {
  $("ring").disabled = true;
  try {
    await send({ is: "ring" });
    asked = now();
    if (pc) pc.later = false;
    draw();
  } catch { say("That didn't work", "Check your internet and try again."); }
  $("ring").disabled = false;
});
$("pin-form").addEventListener("submit", async (event) => {
  event.preventDefault();
  const button = $("pin-form").querySelector("button"), at = sent = now();
  const fail = (why) => {
    if (sent !== at || pc?.pin?.at === at) return;
    [failed, sent, button.disabled] = [why, 0, false];
    draw();
  };
  [button.disabled, failed] = [true, ""];
  draw();
  try {
    await send({ is: "pin", pin: $("pin").value, at });
    setTimeout(() => fail("The PC doesn't answer. Is FarmLink still open there?"), 40_000);
  } catch { fail("That didn't work. Check your internet and try again."); }
});

async function begin() {
  if (!/^[a-z2-9]{26}$/.test(key)) return say("This link isn't complete", "Ask your friend to copy it again in FarmLink: \"Invite\", then \"Copy link\".");
  secrets = await prepare();
  const listen = () => { // it also gets what was written before
    const line = new EventSource(`${secrets.pc}/sse?since=${now() - OLD}`);
    line.onmessage = (event) => take(JSON.parse(event.data));
    line.onopen = () => setTimeout(draw, 1500);
    line.onerror = () => {
      if (line.readyState !== EventSource.CLOSED) return; // it tries again by itself
      if (!pc) say("Your friend's farm can't be found", "Check your internet. This page tries again by itself.");
      setTimeout(listen, 20_000);
    };
  };
  listen();
  setInterval(draw, 15_000);
}
begin();
