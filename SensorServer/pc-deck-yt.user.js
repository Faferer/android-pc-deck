// ==UserScript==
// @name         PC Deck YouTube & YT Music Bridge
// @namespace    https://github.com/Faferer/android-pc-deck
// @version      1.0.0
// @description  Tab-only volume + Like/Dislike sync with Android PC Deck (127.0.0.1:8090)
// @match        https://www.youtube.com/*
// @match        https://music.youtube.com/*
// @grant        GM_xmlhttpRequest
// @connect      127.0.0.1
// @run-at       document-idle
// ==/UserScript==

(function () {
  'use strict';

  const ENDPOINT = 'http://127.0.0.1:8090/api/yt';
  const isYtm = location.hostname === 'music.youtube.com';

  function getLikeBtns() {
    if (isYtm) {
      const bar = document.querySelector('ytmusic-player-bar');
      if (!bar) return { like: null, dislike: null };
      const like = bar.querySelector('#button-shape-like button, yt-button-shape#button-shape-like button, button[aria-label*="Нравится"], button[aria-label*="Like"]');
      const dislike = bar.querySelector('#button-shape-dislike button, yt-button-shape#button-shape-dislike button, button[aria-label*="Не нравится"], button[aria-label*="Dislike"]');
      return { like, dislike };
    }
    const actions = document.querySelector('#above-the-fold #top-level-buttons-computed, ytd-watch-metadata #top-level-buttons-computed');
    if (!actions) return { like: null, dislike: null };
    const like = actions.querySelector('like-button-view-model button, segmented-like-dislike-button-view-model like-button-view-model button');
    const dislike = actions.querySelector('dislike-button-view-model button, segmented-like-dislike-button-view-model dislike-button-view-model button');
    return { like, dislike };
  }

  function isPressed(btn) {
    if (!btn) return false;
    return btn.getAttribute('aria-pressed') === 'true';
  }

  function readState() {
    const vid = document.querySelector('video');
    if (!vid) return null;
    const { like, dislike } = getLikeBtns();
    return {
      site: isYtm ? 'ytmusic' : 'youtube',
      vol: Math.round((vid.volume || 0) * 100),
      muted: !!vid.muted,
      liked: isPressed(like),
      disliked: isPressed(dislike)
    };
  }

  function applyCmd(c) {
    const vid = document.querySelector('video');
    const { like, dislike } = getLikeBtns();
    if (c.cmd === 'like' && like) {
      like.click();
    } else if (c.cmd === 'dislike' && dislike) {
      dislike.click();
    } else if (c.cmd === 'mute' && vid) {
      const muteBtn = document.querySelector('.ytp-mute-button, ytmusic-player-bar .volume');
      if (muteBtn && !isYtm) muteBtn.click();
      else vid.muted = !vid.muted;
    } else if (c.cmd === 'vol' && vid) {
      const v = Math.max(0, Math.min(1, Number(c.value) / 100));
      vid.muted = false;
      vid.volume = v;
      try {
        localStorage.setItem('yt-player-volume', JSON.stringify({
          data: JSON.stringify({ volume: Math.round(v * 100), muted: false }),
          expiration: Date.now() + 2592000000,
          creation: Date.now()
        }));
      } catch (e) {}
    }
  }

  let busy = false;
  function sync() {
    if (busy) return;
    const st = readState();
    if (!st) return;
    const vid = document.querySelector('video');
    if (document.hidden && vid && vid.paused) return;

    busy = true;
    GM_xmlhttpRequest({
      method: 'POST',
      url: ENDPOINT,
      headers: { 'Content-Type': 'application/json' },
      data: JSON.stringify(st),
      timeout: 1200,
      onload: function (res) {
        busy = false;
        try {
          const data = JSON.parse(res.responseText);
          if (data && Array.isArray(data.cmds)) {
            data.cmds.forEach(applyCmd);
          }
        } catch (e) {}
      },
      onerror: function () { busy = false; },
      ontimeout: function () { busy = false; }
    });
  }

  setInterval(sync, 450);
})();
