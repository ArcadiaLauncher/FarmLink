"use strict";
/* FarmLink's touch controls. They sit on top of the stream in Moonlight Web's page and act as one controller.
   This file is loaded before Moonlight Web's own program, which asks the browser for controllers and finds this one. */
(() => {
  // The numbers are where Moonlight Web 3 looks for each button. It has A and B, and X and Y, the other way around than browsers do.
  const KEYS = { b: 0, a: 1, y: 2, x: 3, lb: 4, rb: 5, lt: 6, rt: 7, back: 8, start: 9 };
  const REAL = [1, 0, 3, 2]; // a real controller's first four buttons, in the same order
  const SHORTEST = 70; // milliseconds: the game looks 60 times a second, and a quick tap must not fall in between
  const DEFAULTS = { size: 100, see: 15, buzz: true, left: true, places: {} };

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
    let from = null;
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
      const half = base.offsetWidth / 2;
      from = { x: limit(event.clientX, half, innerWidth - half), y: limit(event.clientY, half, innerHeight - half) };
      if (Math.hypot(event.clientX - from.x, event.clientY - from.y) > reach() * 0.5) from = { x: event.clientX, y: event.clientY };
      base.classList.add("held");
      place(from.x, from.y);
      update(event);
    }, update, () => {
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
      if (id === "gear") return;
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
      if (id === "gear") { if (event?.type === "pointerup") openSettings(); return; }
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
    document.documentElement.classList.toggle("picture-left", settings.left);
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
        <label><input type="checkbox" name="left"> Picture on the left, more room for the buttons</label>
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
    if (!document.fullscreenElement && page.requestFullscreen)
      page.requestFullscreen({ navigationUI: "hide" }).then(() => screen.orientation?.lock?.("landscape")).catch(() => { });
  }

  function start() {
    layer = make("div", "touch", null);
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
    quiet(layer);
    apply();

    // On a PC with a mouse there is nothing to touch, so the controls stay away until a finger does
    if (!matchMedia("(pointer: coarse)").matches) layer.classList.add("away");
    addEventListener("pointerdown", (event) => { if (event.pointerType === "touch" && layer.classList.contains("away")) show(true); }, true);
    addEventListener("pointerup", (event) => {
      if (event.pointerType === "touch" && panel.hidden) wholeScreen();
      try { window.app?.onUserInteraction(); } catch { /* not started yet */ } // browsers keep the sound off until somebody touches the page
    }, true);
    addEventListener("blur", letGo);
    addEventListener("resize", letGo);
    document.addEventListener("visibilitychange", letGo);
    for (const name of ["gesturestart", "dblclick"]) document.addEventListener(name, (event) => event.preventDefault());
  }
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start); else start();
})();
