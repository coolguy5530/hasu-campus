// The web build (M12w): what the player asks of the page around it.
//
// HasuAssetQuery: the page's query for its asset URLs (window.hasuAssetQuery), which HasuPaths.Url appends to every
// StreamingAssets URL: a page that loads the walk from the site's CDN puts its prefix signature there (hasu-web-reader's
// docs/asset-server.md, "Prefix signatures"). Empty when the page sets none (a local server).
//
// HasuAssetUrl: a URL for a file in the archive's bucket (window.hasuAssetUrl(path), path like
// "live/fes-20251228/motion/chunk_0003.bin"), which the page signs as the site signs its own (#139: the Fes×LIVE
// recordings and their audio, streamed from the bucket's live/ as the site's live viewer streams them). Empty when the
// page has no such function (then no concert is offered on the web).
//
// HasuAudio*: a song's audio on the web (#139, WebAudioTrack): the concert's whole audio.m4a in an <audio> element from
// the song's start, decoded by the browser (Unity's own audio can't read AAC on the web, and a song's Ogg cut isn't
// there), its time the song's clock. The clock's start follows the site's live viewer (hasu-web-reader's
// src/live/clock.ts): after play() Chrome's currentTime runs on by one output buffer, holds while the output starts
// (50-270 ms), and only then runs, so the clock is held until the audio's time has paused and moved RESUME_S on, or has
// moved RUN_MAX_MS with no pause; then it runs on the page's clock, eased onto the audio's time on each fresh sample
// (snapped past SNAP_S), and freezes while the audio waits for data or is paused by the browser (then played again,
// once a second). The element pauses itself at the song's end, so a hidden tab (Unity's loop stopped) doesn't play on
// into the next song. Each read notes how far the clock is from the audio's own time, for the sync check
// (HasuAudioStats: a histogram in 0.1 ms steps).
//
// The start in a hidden tab (StartUp): the player's main loop runs on animation frames, which a hidden tab doesn't get,
// so the start (its downloads, its scenes) stood still until the tab was shown. Until StartUp says the walk is up, a
// hidden tab's frames come from a MessageChannel instead, which browsers don't hold back in the background (unlike
// timers, held to one a second, then one a minute); once it's up, a hidden tab rests again. So does one whose start
// never ended (a script's exception stops it without a word), after 10 minutes. The tab going and coming back is logged
// ("[campus] start: …") with the page's clock.
mergeInto(LibraryManager.library, {
  $HasuAudio: {
    tracks: {},
    next: 1,
    STALL_MS: 40,
    MOVED_S: 0.005,
    RESUME_S: 0.02,
    RUN_MAX_MS: 300,
    SNAP_S: 0.25,
    EASE_S: 0.03,
    EASE_FRACTION: 0.25,
    str: function (s) {
      var size = lengthBytesUTF8(s) + 1;
      var buf = _malloc(size);
      stringToUTF8(s, buf, size);
      return buf;
    },
    // the clock at `now` (ms): -1 while it waits for the audio to start, else seconds of the file
    tick: function (t, now) {
      var a = t.audio;
      if (t.error || !t.playing) return -1;
      var at = a.currentTime;
      if (!t.released) {
        if (a.paused || a.seeking || a.readyState < 3) return -1;
        // (the viewer's hold: released once the audio's time, having first moved, fell STALL_MS behind the page's
        // clock and then moved RESUME_S past where it stalled, or has moved RUN_MAX_MS with no such pause)
        if (isNaN(t.movedSince)) {
          if (at > t.holdFrom + HasuAudio.MOVED_S) { t.movedSince = now; t.lastAt = at; t.lastAtTime = now; }
          return -1;
        }
        if (at !== t.lastAt) { t.lastAt = at; t.lastAtTime = now; }
        if (isNaN(t.stalledAt) && now - t.lastAtTime > HasuAudio.STALL_MS) t.stalledAt = at;
        var resumed = !isNaN(t.stalledAt) && at > t.stalledAt + HasuAudio.RESUME_S;
        var ran = isNaN(t.stalledAt) && now - t.movedSince > HasuAudio.RUN_MAX_MS;
        if (!resumed && !ran) return -1;
        t.released = true;
        t.base = at;
        t.baseAt = now;
        t.lastAudio = at;
      }
      // the song's end: held there (the element paused itself, or is about to)
      if (t.atEnd) return t.end;
      // freeze while the audio waits for data, or isn't playing (a stall, or the browser paused it: played again, once a
      // second): from where the clock stood
      var clock = t.base + (t.waiting || a.paused ? 0 : (now - t.baseAt) / 1000);
      if (t.waiting || a.paused) {
        t.base = clock;
        t.baseAt = now;
        if (!t.frozenSince) t.frozenSince = now;
        if (a.paused && !t.ended && now - (t.resumedAt || 0) > 1000) {
          t.resumedAt = now;
          var p = a.play();
          if (p && p.catch) p.catch(function () {});
        }
        return clock;
      }
      t.frozenSince = 0;
      // eased onto the audio's own time on each fresh sample (its currentTime is coarse), snapped past SNAP_S
      if (at !== t.lastAudio) {
        t.lastAudio = at;
        var drift = at - clock;
        if (Math.abs(drift) > HasuAudio.SNAP_S) { t.base = at; t.baseAt = now; clock = at; t.snaps++; }
        else if (Math.abs(drift) > HasuAudio.EASE_S) { t.base += drift * HasuAudio.EASE_FRACTION; clock += drift * HasuAudio.EASE_FRACTION; }
      }
      // never backwards (a frame drawn twice at the same time rather than a step back)
      if (clock < t.lastClock) clock = t.lastClock;
      t.lastClock = clock;
      // the sync check: the clock against the audio's own time now
      var off = Math.abs(clock - at) * 1000;
      t.frames++;
      t.sum += off;
      if (off > t.max) t.max = off;
      t.bins[Math.min(t.bins.length - 1, Math.floor(off * 10))]++;
      return clock;
    },
  },

  HasuAssetQuery__deps: ["$HasuAudio"],
  HasuAssetQuery: function () {
    return HasuAudio.str((typeof window !== "undefined" && window.hasuAssetQuery) || "");
  },

  HasuAssetUrl__deps: ["$HasuAudio"],
  HasuAssetUrl: function (pathPtr) {
    var path = UTF8ToString(pathPtr), url = "";
    try {
      if (typeof window !== "undefined" && typeof window.hasuAssetUrl === "function") url = String(window.hasuAssetUrl(path) || "");
    } catch (e) {
      console.warn("[campus] window.hasuAssetUrl(" + path + "): " + e);
      url = "";
    }
    return HasuAudio.str(url);
  },

  // A song's audio: the file at `url` from `start` to `end` (s). Loads and seeks now; plays at HasuAudioPlay.
  HasuAudioOpen__deps: ["$HasuAudio"],
  HasuAudioOpen: function (urlPtr, start, end) {
    var url = UTF8ToString(urlPtr);
    var a = document.createElement("audio");
    a.preload = "auto";
    var t = {
      audio: a, start: start, end: end, error: "", playing: false, released: false, waiting: false, ended: false,
      holdFrom: start, movedSince: NaN, stalledAt: NaN, lastAt: NaN, lastAtTime: 0, atEnd: false, resumedAt: 0,
      base: 0, baseAt: 0, lastAudio: -1, lastClock: -1, frozenSince: 0, snaps: 0,
      frames: 0, sum: 0, max: 0, bins: new Uint32Array(1001),
    };
    a.addEventListener("error", function () {
      t.error = (a.error && (a.error.message || "media error " + a.error.code)) || "the audio failed to load";
    });
    a.addEventListener("loadedmetadata", function () {
      if (isFinite(a.duration) && a.duration <= start) t.error = "the song starts at " + start.toFixed(1) + " s, after the audio's end";
      else if (Math.abs(a.currentTime - start) > 0.01) a.currentTime = start;
    });
    a.addEventListener("waiting", function () { t.waiting = true; });
    a.addEventListener("playing", function () { t.waiting = false; });
    a.addEventListener("ended", function () { t.ended = true; });
    // (the song's end, also with Unity's loop stopped in a hidden tab: the file plays on past it otherwise)
    a.addEventListener("timeupdate", function () {
      if (!t.atEnd && t.released && a.currentTime >= end) { t.atEnd = true; a.pause(); }
    });
    // (the media fragment seeks before the first byte; loadedmetadata makes sure)
    a.src = url + "#t=" + start.toFixed(3);
    a.load();
    var id = HasuAudio.next++;
    HasuAudio.tracks[id] = t;
    return id;
  },

  // Play (once the show is ready): a refusal (autoplay) counts as the track's error.
  HasuAudioPlay__deps: ["$HasuAudio"],
  HasuAudioPlay: function (id) {
    var t = HasuAudio.tracks[id];
    if (!t || t.playing) return;
    t.playing = true;
    t.holdFrom = Math.max(t.start, t.audio.currentTime);
    var p = t.audio.play();
    if (p && p.catch) p.catch(function (e) { if (!t.error) t.error = "the browser didn't play the audio (" + (e && e.message || e) + ")"; });
  },

  // The song's clock (seconds from its start), or -1 while the audio prepares or starts, or -2 on an error.
  HasuAudioTime__deps: ["$HasuAudio"],
  HasuAudioTime: function (id) {
    var t = HasuAudio.tracks[id];
    if (!t) return -2;
    if (t.error) return -2;
    var clock = HasuAudio.tick(t, performance.now());
    return clock < 0 ? -1 : clock - t.start;
  },

  // 0 playing (or preparing), 1 frozen (waiting for data, or paused by the browser), 2 the file ended, 3 an error
  // (HasuAudioError), 4 the song's end reached.
  HasuAudioState__deps: ["$HasuAudio"],
  HasuAudioState: function (id) {
    var t = HasuAudio.tracks[id];
    if (!t || t.error) return 3;
    if (t.atEnd) return 4;
    if (t.ended) return 2;
    return t.released && (t.waiting || t.audio.paused) ? 1 : 0;
  },

  // How long (s) the clock has been frozen waiting for data, 0 if it isn't.
  HasuAudioFrozen__deps: ["$HasuAudio"],
  HasuAudioFrozen: function (id) {
    var t = HasuAudio.tracks[id];
    return t && t.frozenSince ? (performance.now() - t.frozenSince) / 1000 : 0;
  },

  HasuAudioError__deps: ["$HasuAudio"],
  HasuAudioError: function (id) {
    var t = HasuAudio.tracks[id];
    return HasuAudio.str(t ? t.error : "no such track");
  },

  // The sync check so far: how far the clock read each frame was from the audio's own time (ms), and the start's waits.
  HasuAudioStats__deps: ["$HasuAudio"],
  HasuAudioStats: function (id) {
    var t = HasuAudio.tracks[id];
    if (!t) return HasuAudio.str("");
    var n = t.frames, a = t.audio, buffered = 0, p95 = 0;
    for (var i = 0; i < a.buffered.length; i++) buffered += a.buffered.end(i) - a.buffered.start(i);
    for (var k = 0, c = 0; k < t.bins.length; k++) { c += t.bins[k]; if (c >= n * 0.95) { p95 = (k + 1) / 10; break; } }
    var s = n === 0 ? "no frames" :
      n + " frames, clock vs audio mean " + (t.sum / n).toFixed(1) + " ms, p95 under " + p95.toFixed(1) + " ms, max " +
      t.max.toFixed(1) + " ms";
    s += ", " + t.snaps + " snaps, " + buffered.toFixed(0) + " s buffered";
    return HasuAudio.str(s);
  },

  HasuAudioClose__deps: ["$HasuAudio"],
  HasuAudioClose: function (id) {
    var t = HasuAudio.tracks[id];
    if (!t) return;
    delete HasuAudio.tracks[id];
    try {
      t.audio.pause();
      // (the download stops with its source)
      t.audio.removeAttribute("src");
      t.audio.load();
    } catch (e) {}
  },

  $HasuStart__deps: ["$Browser"],
  $HasuStart__postset: "HasuStart.install();",
  $HasuStart: {
    starting: true,
    /** the page's clock (ms) after which a hidden tab rests even if the walk isn't up */
    limit: 600000,
    /** the frame callbacks asked for and not yet run, each once-only */
    waiting: [],
    queue: [],
    channel: null,
    hiddenSince: -1,
    hiddenMs: 0,
    seconds: function () {
      return (performance.now() / 1000).toFixed(1) + " s";
    },
    soon: function (f) {
      HasuStart.queue.push(f);
      HasuStart.channel.port2.postMessage(0);
    },
    install: function () {
      if (typeof document === "undefined" || typeof MessageChannel === "undefined") return;
      HasuStart.channel = new MessageChannel();
      HasuStart.channel.port1.onmessage = function () {
        var f = HasuStart.queue.shift();
        if (f) f(performance.now());
      };
      var raf = Browser.requestAnimationFrame;
      Browser.requestAnimationFrame = function (func) {
        if (HasuStart.starting && performance.now() > HasuStart.limit) {
          HasuStart.starting = false;
          console.log("[campus] start: not over after " + HasuStart.limit / 1000 + " s; a hidden tab rests again");
        }
        if (!HasuStart.starting) return raf(func);
        var ran = false;
        var once = function (t) {
          if (ran) return;
          ran = true;
          var i = HasuStart.waiting.indexOf(once);
          if (i >= 0) HasuStart.waiting.splice(i, 1);
          func(t);
        };
        HasuStart.waiting.push(once);
        if (document.hidden) HasuStart.soon(once);
        else raf(once);
      };
      // the time hidden before now (Chrome lists the page's visibility since it opened; elsewhere it's counted from here)
      var seen = performance.getEntriesByType ? performance.getEntriesByType("visibility-state") : [];
      seen.forEach(function (e) {
        if (e.name === "hidden" && HasuStart.hiddenSince < 0) HasuStart.hiddenSince = e.startTime;
        else if (e.name === "visible" && HasuStart.hiddenSince >= 0) {
          HasuStart.hiddenMs += e.startTime - HasuStart.hiddenSince;
          HasuStart.hiddenSince = -1;
        }
      });
      if (document.hidden) {
        if (HasuStart.hiddenSince < 0) HasuStart.hiddenSince = performance.now();
        console.log("[campus] start: the tab is in the background (since " + (HasuStart.hiddenSince / 1000).toFixed(1) +
          " s) at " + HasuStart.seconds() + "; loading on there");
      } else if (HasuStart.hiddenSince >= 0) {
        HasuStart.hiddenMs += performance.now() - HasuStart.hiddenSince;
        HasuStart.hiddenSince = -1;
      }
      document.addEventListener("visibilitychange", HasuStart.changed);
    },
    changed: function () {
      if (!HasuStart.starting) return;
      if (document.hidden) {
        HasuStart.hiddenSince = performance.now();
        console.log("[campus] start: the tab went to the background at " + HasuStart.seconds() + "; loading on there");
        // (the frame already asked for would wait for the tab to come back)
        HasuStart.waiting.slice().forEach(HasuStart.soon);
      } else if (HasuStart.hiddenSince >= 0) {
        HasuStart.hiddenMs += performance.now() - HasuStart.hiddenSince;
        HasuStart.hiddenSince = -1;
        console.log("[campus] start: the tab came back to the front at " + HasuStart.seconds());
      }
    },
  },

  /** The page's clock (seconds since it opened), which the page's own lines use too. */
  HasuNow__deps: ["$HasuStart"],
  HasuNow: function () {
    return performance.now() / 1000;
  },

  /** Seconds the tab has been hidden since the page opened (as far as the player has seen). */
  HasuHiddenSeconds__deps: ["$HasuStart"],
  HasuHiddenSeconds: function () {
    var ms = HasuStart.hiddenMs + (HasuStart.hiddenSince >= 0 ? performance.now() - HasuStart.hiddenSince : 0);
    return ms / 1000;
  },

  /** The walk is up (or its start failed): a hidden tab's frames stop, as a hidden tab's should. */
  HasuStartOver__deps: ["$HasuStart"],
  HasuStartOver: function () {
    HasuStart.starting = false;
  },

  /**
   * The page and the player's own downloads, as the browser timed them, logged once at the start: the page's own load,
   * the signer's signatures (campus-full.html asks for them first) and the loader, data, framework and code, each with
   * when it began and ended on the page's clock, and its size where the server lets the page see it.
   */
  HasuLogDownloads: function () {
    if (typeof performance === "undefined" || !performance.getEntriesByType) return;
    var s = function (ms) {
      return (ms / 1000).toFixed(1) + " s";
    };
    var page = performance.getEntriesByType("navigation")[0];
    if (page) console.log("[campus] start: the page loaded at " + s(page.domContentLoadedEventEnd));
    performance.getEntriesByType("resource").forEach(function (e) {
      var m = /\/(sign-prefixes)\b|\/Build\/([^/?]+)/.exec(e.name);
      if (!m) return;
      m[1] = m[1] || m[2];
      var size = e.encodedBodySize > 0 ? ", " + (e.encodedBodySize / 1e6).toFixed(1) + " MB" : "";
      console.log("[campus] start: " + m[1] + " downloaded from " + s(e.startTime) + " to " + s(e.responseEnd) +
        " (" + s(e.responseEnd - e.startTime) + size + ")");
    });
  },
});
