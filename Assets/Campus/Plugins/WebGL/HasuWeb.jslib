// The web build (M12w): the page's query for its asset URLs (window.hasuAssetQuery), which HasuPaths.Url appends to every
// StreamingAssets URL: a page that loads the walk from the site's CDN puts its prefix signature there (hasu-web-reader's
// docs/asset-server.md, "Prefix signatures"). Empty when the page sets none (a local server).
//
// The start in a hidden tab (StartUp): the player's main loop runs on animation frames, which a hidden tab doesn't get,
// so the start (its downloads, its scenes) stood still until the tab was shown. Until StartUp says the walk is up, a
// hidden tab's frames come from a MessageChannel instead, which browsers don't hold back in the background (unlike
// timers, held to one a second, then one a minute); once it's up, a hidden tab rests again. So does one whose start
// never ended (a script's exception stops it without a word), after 10 minutes. The tab going and coming back is logged
// ("[campus] start: …") with the page's clock.
mergeInto(LibraryManager.library, {
  HasuAssetQuery: function () {
    var q = (typeof window !== "undefined" && window.hasuAssetQuery) || "";
    var size = lengthBytesUTF8(q) + 1;
    var buf = _malloc(size);
    stringToUTF8(q, buf, size);
    return buf;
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
