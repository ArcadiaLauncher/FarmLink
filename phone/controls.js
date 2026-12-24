"use strict";
/* FarmLink's touch controls. They sit on top of the stream in Moonlight Web's page and act as one controller.
   This file is loaded before Moonlight Web's own program, which asks the browser for controllers and finds this one. */
(() => {
  // The numbers are where Moonlight Web 3 looks for each button. It has A and B, and X and Y, the other way around than browsers do.
  const KEYS = { b: 0, a: 1, y: 2, x: 3, lb: 4, rb: 5, lt: 6, rt: 7, back: 8, start: 9 };
  const REAL = [1, 0, 3, 2]; // a real controller's first four buttons, in the same order
  const SHORTEST = 70; // milliseconds: the game looks 60 times a second, and a quick tap must not fall in between
  const DEFAULTS = { size: 100, see: 15, buzz: true, aside: false, whole: true, places: {} };
  const canFill = Boolean(document.documentElement.requestFullscreen), isIPhone = /iPhone|iPod/.test(navigator.userAgent); // an iPhone only lets videos fill the screen

  // x and y are the middle of a button, counted from the bottom right corner in hundredths of the screen's height
  const BUTTONS = [
    { id: "tool", key: "x", label: "Use tool", size: 25, x: 17, y: 20, big: true },
    { id: "do", key: "a", label: "Do / OK", size: 19, x: 41, y: 14 },
    { id: "craft", key: "y", label: "Craft", size: 16, x: 38, y: 36 },
    { id: "menu", key: "b", label: "Menu / Back", size: 16, x: 17, y: 44 },
    { id: "last", key: "lt", label: "Previous", size: 14, x: 31, y: 56 },
    { id: "next", key: "rt", label: "Next", size: 14, x: 13, y: 63 },
  ];
  const SMALL = [
    { id: "gear", label: "Settings of these buttons", x: 8 },
    { id: "journal", key: "back", label: "Journal", x: 21 },
    { id: "rows", key: "rb", label: "Next row of items", x: 34 },
    ...(canFill || (isIPhone && !navigator.standalone) ? [{ id: "full", label: "Full screen", x: 47 }] : []),
  ];

  const load = () => { try { return { ...DEFAULTS, ...JSON.parse(localStorage.getItem("farmlink-touch")) }; } catch { return { ...DEFAULTS }; } };
  const settings = load();
  const save = () => { try { localStorage.setItem("farmlink-touch", JSON.stringify(settings)); } catch { /* private window */ } };
  const limit = (value, low, high) => Math.min(high, Math.max(low, value));

  /* ---------- the controller that Moonlight Web sees */

  const buzz = (milliseconds) => { if (settings.buzz) navigator.vibrate?.(milliseconds); };
  const pad = {
    id: "FarmLink touch controls", index: 0, connected: true, mapping: "standard", timestamp: 0, axes: [0, 0, 0, 0],
    buttons: Array.from({ length: 17 }, () => ({ pressed: false, touched: false, value: 0 })),
    vibrationActuator: {
      type: "dual-rumble", effects: ["dual-rumble"],
      playEffect: async (_, { duration = 50, strongMagnitude = 0, weakMagnitude = 0 } = {}) => {
        const real = realPad();
        if (real) await real.vibrationActuator?.playEffect?.("dual-rumble", { duration, strongMagnitude, weakMagnitude });
        else if (Math.max(strongMagnitude, weakMagnitude) > 0.05) buzz(duration);
        return "complete";
      },
      reset: async () => "complete",
    },
  };
  const touch = { buttons: new Array(17).fill(0), axes: [0, 0, 0, 0] };
  const native = navigator.getGamepads?.bind(navigator) ?? (() => []); // browsers only offer it on secure pages
  let usesReal = false, layer = null;

  const realPad = () => [...native()].find((found) => found?.connected && found.mapping === "standard");

  function refresh() {
    const real = realPad();
    if (real && !usesReal && (real.buttons.some((button) => button.pressed) || real.axes.some((axis) => Math.abs(axis) > 0.5))) show(false);
    if (!real && usesReal) show(true);
    pad.buttons.forEach((button, i) => {
      const value = usesReal ? real.buttons[REAL[i] ?? i]?.value ?? 0 : touch.buttons[i];
      button.value = value;
      button.pressed = button.touched = value > 0.3;
    });
    pad.axes = usesReal ? [...real.axes].slice(0, 4) : [...touch.axes];
    pad.timestamp = performance.now();
  }
  function getGamepads() { refresh(); return [pad]; }
  Object.defineProperty(navigator, "getGamepads", { value: getGamepads, configurable: true });
  // Moonlight Web always has exactly one controller, so the game never sees a second player
  for (const name of ["gamepadconnected", "gamepaddisconnected"]) addEventListener(name, (event) => event.stopImmediatePropagation(), true);

  /** Send a change at once, and not only with the next picture. */
  function send() { try { window.app?.stream?.getInput().onGamepadUpdate(); } catch { /* not connected yet */ } }

  // Closing the page ends the stream right away. Otherwise the PC would wait half a minute for the phone to come back.
  addEventListener("pagehide", () => { letGo(); try { window.app?.stream?.stop(); } catch { /* it has already ended */ } });
  addEventListener("pageshow", (event) => { if (event.persisted) location.reload(); });

  function press(key, down) {
    const i = KEYS[key];
    touch.buttons[i] = down ? 1 : 0;
    send();
  }

  /* ---------- fingers on the picture: the friend's game gets the place itself, as if a mouse was there */

  const TAP = 250, HOLD = 180, FAR = 0.03, NOTCH = 0.07; // milliseconds, and parts of the screen's height
  let line = null, onScreen = "0", pointed = 0;

  function connect() {
    try { line = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/touch`); } catch { return; }
    line.onmessage = ({ data }) => {
      if (data === onScreen) return;
      for (const stop of [...releases]) if (!["menu", "do"].includes(stop.element.dataset.id)) stop(); // these two stay, so a press at this moment still counts
      onScreen = data;
      layer.classList.toggle("menu", data !== "0");
    };
    line.onclose = () => { line.onmessage?.({ data: "0" }); setTimeout(connect, 2000); };
  }
  function tell(kind, x, y) { if (line?.readyState === 1) line.send(`${kind} ${x.toFixed(4)} ${y.toFixed(4)}`); }

  /** Where in the picture this is, from 0 to 1, or nothing next to it. */
  function spotOf(event) {
    const video = document.querySelector(".video-stream"), box = video?.getBoundingClientRect();
    if (!box?.width || !video.videoWidth) return null;
    const scale = Math.min(box.width / video.videoWidth, box.height / video.videoHeight), wide = video.videoWidth * scale, high = video.videoHeight * scale;
    const x = (event.clientX - box.left - (box.width - wide) / 2) / wide, y = (event.clientY - box.top - (box.height - high) / 2) / high;
    return x < -0.02 || x > 1.02 || y < -0.02 || y > 1.02 ? null : [limit(x, 0, 1), limit(y, 0, 1)];
  }

  /** Tap to click. Hold to drag, swipe up or down to scroll, and tap with a second finger for a right click. */
  function addFinger(area) {
    let from = null, does = "", since = 0, waiting = 0, last = null, scrolled = 0;
    const grab = () => { does = "drag"; tell("d", ...from.spot); };
    hold(area, (event) => {
      const spot = spotOf(event);
      does = spot ? "" : "nothing";
      from = { x: event.clientX, y: event.clientY, spot, finger: event.pointerId };
      last = spot; since = performance.now(); scrolled = event.clientY;
      if (!spot || onScreen === "0") return;
      tell("m", ...spot);
      if (onScreen === "1") waiting = setTimeout(grab, HOLD);
    }, (event) => {
      if (does === "nothing") return;
      last = spotOf(event) ?? last;
      const x = event.clientX - from.x, y = event.clientY - from.y;
      if (!does && Math.hypot(x, y) > FAR * innerHeight) {
        clearTimeout(waiting);
        if (onScreen === "1" && Math.abs(y) > 1.2 * Math.abs(x)) does = "scroll";
        else if (onScreen === "1") grab();
        else does = onScreen === "2" ? "map" : "nothing";
      }
      if (does === "scroll")
        for (let step; Math.abs(step = event.clientY - scrolled) > NOTCH * innerHeight;) {
          tell("w", Math.sign(step), 0);
          scrolled += Math.sign(step) * NOTCH * innerHeight;
        }
      if ((does === "drag" || does === "map") && performance.now() - pointed > 12) { pointed = performance.now(); tell("m", ...last); }
    }, (event) => {
      clearTimeout(waiting);
      if (does === "drag") tell("u", ...last);
      else if (does === "map") { tell("m", ...last); tell("c", ...last); }
      else if (!does && event?.type === "pointerup" && (onScreen !== "0" || performance.now() - since < TAP)) { buzz(8); tell("t", ...from.spot); }
      from = null;
    });
    area.addEventListener("pointerdown", (event) => {
      if (!from || event.pointerId === from.finger || does || onScreen !== "1") return;
      clearTimeout(waiting);
      does = "nothing";
      buzz(8);
      tell("r", ...from.spot);
    });
  }

  /* ---------- fingers */

  const releases = new Set();
  function hold(element, begin, move, end) {
    let finger = null;
    const stop = (event) => {
      if (event && event.pointerId !== finger) return;
      finger = null;
      releases.delete(stop);
      end(event);
    };
    stop.element = element;
    element.addEventListener("pointerdown", (event) => {
      if (finger !== null || event.button > 0) return;
      finger = event.pointerId;
      try { element.setPointerCapture(finger); } catch { /* the finger is already gone */ }
      releases.add(stop);
      begin(event);
    });
    element.addEventListener("pointermove", (event) => { if (event.pointerId === finger) move(event); });
    for (const name of ["pointerup", "pointercancel", "lostpointercapture"]) element.addEventListener(name, stop);
  }
  function letGo() { for (const stop of [...releases]) stop(); touch.buttons.fill(0); touch.axes.fill(0); send(); }

  const make = (tag, className, parent, text) => {
    const element = document.createElement(tag);
    element.className = className;
    if (text) element.textContent = text;
    parent?.append(element);
    return element;
  };

  /** A stick that appears where the finger lands and follows it when the finger goes too far. */
  function addStick(name, axis, area) {
    const base = make("div", `stick ${name}`, area);
    make("div", "knob", base);
    let from = null, began = null;
    const reach = () => base.offsetWidth * 0.36;
    const place = (x, y) => { base.style.left = `${x}px`; base.style.top = `${y}px`; };
    const update = (event) => {
      let x = event.clientX - from.x, y = event.clientY - from.y;
      const far = Math.hypot(x, y), most = reach();
      if (far > most * 1.7) { // pull the stick along
        const step = 1 - most * 1.7 / far;
        from = { x: from.x + x * step, y: from.y + y * step };
        place(from.x, from.y);
        x = event.clientX - from.x; y = event.clientY - from.y;
      }
      const length = Math.hypot(x, y), strength = limit((length / most - 0.15) / 0.75, 0, 1);
      touch.axes[axis] = length ? x / length * strength : 0;
      touch.axes[axis + 1] = length ? y / length * strength : 0;
      const shown = Math.min(length, most);
      base.style.setProperty("--kx", `${length ? x / length * shown : 0}px`);
      base.style.setProperty("--ky", `${length ? y / length * shown : 0}px`);
      send();
    };
    hold(area, (event) => {
      began = { x: event.clientX, y: event.clientY, far: false, since: performance.now() };
      const half = base.offsetWidth / 2;
      from = { x: limit(event.clientX, half, innerWidth - half), y: limit(event.clientY, half, innerHeight - half) };
      if (Math.hypot(event.clientX - from.x, event.clientY - from.y) > reach() * 0.5) from = { x: event.clientX, y: event.clientY };
      base.classList.add("held");
      place(from.x, from.y);
      update(event);
    }, (event) => {
      began.far ||= Math.hypot(event.clientX - began.x, event.clientY - began.y) > FAR * innerHeight;
      update(event);
    }, (event) => {
      const spot = event?.type === "pointerup" && !began.far && performance.now() - began.since < TAP && spotOf(event);
      if (spot) tell("t", ...spot); // too short to walk: a tap on something in the picture
      from = null;
      base.classList.remove("held");
      base.removeAttribute("style");
      touch.axes[axis] = touch.axes[axis + 1] = 0;
      send();
    });
  }

  function addButton({ id, key, label, size, x, y, big }, parent, small = false) {
    const button = make("div", `button ${small ? "small" : ""} ${big ? "big" : ""}`, parent);
    button.dataset.id = id;
    button.setAttribute("role", "button");
    button.setAttribute("aria-label", label);
    const icon = make("img", "", button);
    icon.src = `farmlink/touch-${id}.png`;
    icon.alt = "";
    icon.draggable = false;
    if (!small) make("span", "", button, label);
    button.style.setProperty("--x", settings.places[id]?.x ?? x);
    button.style.setProperty("--y", settings.places[id]?.y ?? y ?? 0);
    if (size) button.style.setProperty("--d", size);
    let since = 0, drag = null;
    hold(button, (event) => {
      if (layer.classList.contains("moving") && !small) {
        drag = { x: event.clientX, y: event.clientY, left: Number(button.style.getPropertyValue("--x")), top: Number(button.style.getPropertyValue("--y")) };
        return;
      }
      button.classList.add("held");
      buzz(8);
      if (!key) return;
      since = performance.now();
      press(key, true);
    }, (event) => {
      if (!drag) return;
      const unit = innerHeight / 100, half = size / 2;
      const place = {
        x: Math.round(limit(drag.left - (event.clientX - drag.x) / unit, half, innerWidth / unit - half)),
        y: Math.round(limit(drag.top - (event.clientY - drag.y) / unit, half, 100 - half)),
      };
      settings.places[id] = place;
      button.style.setProperty("--x", place.x);
      button.style.setProperty("--y", place.y);
    }, (event) => {
      if (drag) { drag = null; save(); return; }
      button.classList.remove("held");
      if (!key) { if (event?.type === "pointerup") (id === "gear" ? openSettings : switchWhole)(); return; }
      const presses = since;
      setTimeout(() => { if (since === presses) press(key, false); }, event ? Math.max(0, since + SHORTEST - performance.now()) : 0);
    });
    return button;
  }

  /* ---------- settings */

  let panel = null;
  function apply() {
    layer.style.setProperty("--size", settings.size / 100);
    layer.style.setProperty("--see", 1 - settings.see / 100);
    document.documentElement.classList.toggle("picture-left", settings.aside);
  }
  function openSettings() {
    letGo();
    panel.hidden = false;
  }
  function addSettings() {
    panel = make("div", "panel", document.body);
    panel.hidden = true;
    panel.innerHTML = `
      <div class="paper" role="dialog" aria-label="Touch controls">
        <h2>Touch controls</h2>
        <label>Size <input type="range" name="size" min="70" max="140" step="5"></label>
        <label>See-through <input type="range" name="see" min="0" max="75" step="5"></label>
        <p>In menus: tap, hold and drag, or swipe to scroll.</p>
        <label><input type="checkbox" name="aside"> Picture on the left, more room for the buttons</label>
        ${navigator.vibrate ? '<label><input type="checkbox" name="buzz"> Vibrate</label>' : ""}
        <div class="row"><button data-do="move">Move buttons</button><button data-do="reset">Reset</button></div>
        <div class="row"><button data-do="quit">Stop playing</button><button data-do="close" class="lit">Done</button></div>
      </div>`;
    const inputs = [...panel.querySelectorAll("input")];
    const fill = () => inputs.forEach((input) => { if (input.type === "checkbox") input.checked = settings[input.name]; else input.value = settings[input.name]; });
    fill();
    panel.addEventListener("input", ({ target }) => { settings[target.name] = target.type === "checkbox" ? target.checked : Number(target.value); apply(); save(); });
    panel.addEventListener("click", ({ target }) => {
      const what = target.dataset.do;
      if (what === "close" || target === panel) panel.hidden = true;
      if (what === "move") { panel.hidden = true; layer.classList.add("moving"); }
      if (what === "quit") { letGo(); location.href = "./"; }
      if (what === "reset") {
        Object.assign(settings, DEFAULTS, { places: {} });
        for (const { id, x, y } of BUTTONS) {
          const button = layer.querySelector(`[data-id=${id}]`);
          button.style.setProperty("--x", x);
          button.style.setProperty("--y", y);
        }
        fill(); apply(); save();
      }
    });
    quiet(panel);
  }

  /** Keep touches on FarmLink's own things away from Moonlight Web, which would turn them into mouse clicks. */
  function quiet(element) {
    for (const name of ["touchstart", "touchmove", "touchend", "touchcancel", "mousedown", "mouseup", "mousemove", "wheel", "contextmenu", "keydown", "keyup"])
      element.addEventListener(name, (event) => {
        event.stopPropagation();
        if (element === layer && event.cancelable) event.preventDefault();
      }, { passive: false });
  }

  /* ---------- start */

  function show(on) {
    usesReal = !on;
    if (!layer) return;
    if (!on) { touch.buttons.fill(0); touch.axes.fill(0); }
    layer.classList.toggle("away", !on);
  }

  function wholeScreen() {
    const page = document.documentElement;
    if (settings.whole && canFill && !document.fullscreenElement)
      page.requestFullscreen({ navigationUI: "hide" }).then(() => screen.orientation?.lock?.("landscape")).catch(() => { });
  }
  function switchWhole() {
    if (!canFill) { letGo(); help.hidden = false; return; }
    settings.whole = !document.fullscreenElement;
    save();
    if (settings.whole) wholeScreen(); else document.exitFullscreen();
  }

  let help = null;
  function addHelp() {
    help = make("div", "panel", document.body);
    help.hidden = true;
    help.innerHTML = `
      <div class="paper" role="dialog" aria-label="Full screen on an iPhone">
        <h2>Full screen on an iPhone</h2>
        <p>Safari can't do it by itself, but a FarmLink on your Home Screen can:</p>
        <ol><li>Tap <b>Stop playing</b> here. If there is a compass at the top right, tap that too.</li><li>Tap <b>Share</b> in Safari, then <b>Add to Home Screen</b>.</li><li>Open FarmLink from there and tap <b>Play</b>.</li></ol>
        ${location.protocol === "https:" ? "<p>This lasts until your friend sends a new link.</p>" : ""}
        <div class="row"><button data-do="quit">Stop playing</button><button data-do="close" class="lit">Done</button></div>
      </div>`;
    help.addEventListener("click", ({ target }) => {
      if (target.dataset.do === "quit") location.href = "./";
      if (target.dataset.do === "close" || target === help) help.hidden = true;
    });
    quiet(help);
  }

  /** An iPhone can still push the page away, for example when its own bars come and go. */
  function pin() {
    if (scrollX || scrollY || visualViewport?.offsetTop || visualViewport?.offsetLeft) scrollTo(0, 0);
  }

  function start() {
    layer = make("div", "touch", null);
    addFinger(make("div", "finger", layer));
    addStick("walk", 0, make("div", "area walk-area", layer));
    addStick("aim", 2, make("div", "area aim-area", layer));
    for (const button of BUTTONS) addButton(button, layer);
    for (const button of SMALL) addButton(button, layer, true);
    make("div", "ready", layer, "Drag the buttons where you want them, then tap here").addEventListener("pointerup", () => layer.classList.remove("moving"));
    document.body.append(layer);
    const turn = make("div", "turn", document.body);
    make("img", "", turn).src = "farmlink/touch-turn.png";
    make("p", "", turn, "Turn your phone sideways");
    addSettings();
    addHelp();
    quiet(layer);
    apply();
    connect();

    // On a PC with a mouse there is nothing to touch, so the controls stay away until a finger does
    if (!matchMedia("(pointer: coarse)").matches) layer.classList.add("away");
    addEventListener("pointerdown", (event) => { if (event.pointerType === "touch" && layer.classList.contains("away")) show(true); }, true);
    addEventListener("pointerup", (event) => {
      if (event.pointerType === "touch" && panel.hidden && !event.target.closest?.("[data-id=full]")) wholeScreen();
    }, true);
    for (const name of ["pointerup", "touchend"]) // browsers keep the sound off until somebody touches the page, and not all of them count both
      addEventListener(name, () => { try { window.app?.onUserInteraction(); } catch { /* not started yet */ } }, true);
    for (const [what, name] of [[window, "scroll"], [window, "resize"], [window, "focusout"], [window.visualViewport, "scroll"], [window.visualViewport, "resize"]])
      what?.addEventListener(name, pin);
    document.addEventListener("touchmove", (event) => { if (event.cancelable && !event.target.closest?.(".paper, .modal-background")) event.preventDefault(); }, { passive: false });
    addEventListener("blur", letGo);
    addEventListener("resize", letGo);
    document.addEventListener("visibilitychange", letGo);
    for (const name of ["gesturestart", "dblclick"]) document.addEventListener(name, (event) => event.preventDefault());
  }
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start); else start();
})();
