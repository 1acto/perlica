(function () {
  'use strict';

  var STORAGE_KEY = 'perlica-theme';
  var RELEASES_API = 'https://api.github.com/repos/1acto/perlica/releases?per_page=5';

  /* ---- 1. Branded Preloader & Hero Entrance ---- */
  function initPreloader() {
    var preloader = document.getElementById('preloader');
    var heroRevealed = false;

    function playHeroEntrance() {
      if (heroRevealed || !window.gsap) {
        return;
      }
      heroRevealed = true;
      window.gsap.from('.hero-badge, .hero-title, .hero-subtitle, .hero-actions, .trust-strip', {
        y: 24,
        opacity: 0,
        duration: 0.72,
        stagger: 0.08,
        ease: 'power3.out',
        clearProps: 'transform,opacity'
      });
    }

    function dismissPreloader() {
      if (!preloader || preloader.classList.contains('is-done')) {
        return;
      }
      preloader.classList.add('is-done');
      setTimeout(function () {
        preloader.setAttribute('hidden', 'hidden');
      }, 460);
      playHeroEntrance();
    }

    setTimeout(dismissPreloader, 950);
    setTimeout(dismissPreloader, 1800);
  }

  /* ---- 2. Theme Toggle ---- */
  function getActiveTheme() {
    return document.documentElement.dataset.theme === 'light' ? 'light' : 'dark';
  }

  function applyTheme(theme) {
    var toggle = document.getElementById('theme-toggle');
    var metaTheme = document.querySelector('meta[name="theme-color"]');
    var isDark = theme === 'dark';

    document.documentElement.dataset.theme = theme;
    if (toggle) {
      toggle.setAttribute('aria-pressed', isDark ? 'false' : 'true');
      toggle.setAttribute('aria-label', isDark ? 'Switch to light mode' : 'Switch to dark mode');
    }
    if (metaTheme) {
      metaTheme.setAttribute('content', isDark ? '#0B0E14' : '#EEF3FA');
    }
  }

  function initThemeToggle() {
    var toggle = document.getElementById('theme-toggle');
    applyTheme(getActiveTheme());
    if (!toggle) {
      return;
    }

    toggle.addEventListener('click', function () {
      var next = getActiveTheme() === 'dark' ? 'light' : 'dark';
      try {
        localStorage.setItem(STORAGE_KEY, next);
      } catch (e) {}
      applyTheme(next);
    });
  }

  /* ---- 3. Live GitHub Releases & Changelog Hydration ---- */
  function formatReleaseDate(iso) {
    if (!iso) {
      return '';
    }
    var d = new Date(iso);
    if (isNaN(d.getTime())) {
      return '';
    }
    try {
      return d.toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' });
    } catch (e) {
      return '';
    }
  }

  function extractReleaseCodename(releaseName) {
    if (typeof releaseName !== 'string') {
      return '';
    }
    var match = releaseName.match(/(?:\u2014|\u2013|\u00B7|\s-\s)\s*([^\r\n]+)$/);
    if (match && match[1]) {
      return match[1].replace(/^["'\u201C\u201D]+|["'\u201C\u201D]+$/g, '').trim();
    }
    var quoted = releaseName.match(/["\u201C]([^"\u201D]+)["\u201D]\s*$/);
    return quoted && quoted[1] ? quoted[1].trim() : '';
  }

  function initReleaseHydration() {
    var tagEls = document.querySelectorAll('[data-release-tag]');
    var codenameEls = document.querySelectorAll('[data-release-codename]');
    var codenameSepEls = document.querySelectorAll('[data-release-codename-sep]');
    var linkEls = document.querySelectorAll('[data-download-link]');
    var metaEls = document.querySelectorAll('[data-download-meta]');
    var titleEl = document.querySelector('[data-release-title]');
    var dateEl = document.querySelector('[data-release-date]');
    var urlEl = document.querySelector('[data-release-url]');
    var listEl = document.getElementById('changelog-list');

    fetch(RELEASES_API, {
      headers: { Accept: 'application/vnd.github+json' }
    })
      .then(function (res) {
        if (!res.ok) {
          throw new Error('HTTP ' + res.status);
        }
        return res.json();
      })
      .then(function (releases) {
        if (!Array.isArray(releases)) {
          return;
        }
        var latest = releases.find(function (r) {
          return r && !r.draft;
        });
        if (!latest) {
          return;
        }

        if (latest.tag_name) {
          tagEls.forEach(function (el) {
            el.textContent = latest.tag_name;
          });
        }

        if (latest.name) {
          var codename = extractReleaseCodename(latest.name);
          if (codename) {
            codenameEls.forEach(function (el) {
              el.textContent = codename;
              el.hidden = false;
            });
            codenameSepEls.forEach(function (el) {
              el.hidden = false;
            });
          } else {
            codenameEls.forEach(function (el) {
              el.hidden = true;
            });
            codenameSepEls.forEach(function (el) {
              el.hidden = true;
            });
          }
        }

        if (titleEl && (latest.name || latest.tag_name)) {
          titleEl.textContent = latest.name || ('Perlica ' + latest.tag_name);
        }

        if (dateEl && latest.published_at) {
          var formatted = formatReleaseDate(latest.published_at);
          if (formatted) {
            dateEl.textContent = formatted;
          }
        }

        if (urlEl && latest.html_url) {
          urlEl.setAttribute('href', latest.html_url);
        }

        var assets = Array.isArray(latest.assets) ? latest.assets : [];
        var zipAsset = assets.find(function (a) {
          return a && typeof a.name === 'string' && /win-x64.*\.zip$/i.test(a.name);
        }) || assets.find(function (a) {
          return a && typeof a.name === 'string' && /\.zip$/i.test(a.name);
        });

        if (zipAsset && zipAsset.browser_download_url) {
          linkEls.forEach(function (el) {
            el.setAttribute('href', zipAsset.browser_download_url);
          });
          var tag = latest.tag_name || 'Latest';
          var metaText = typeof zipAsset.size === 'number' && zipAsset.size > 0
            ? tag + ' \u00B7 ' + (zipAsset.size / (1024 * 1024)).toFixed(1) + ' MB \u00B7 Unzip & run'
            : tag + ' \u00B7 Unzip & run';
          metaEls.forEach(function (el) {
            el.textContent = metaText;
          });
        } else if (latest.html_url) {
          linkEls.forEach(function (el) {
            el.setAttribute('href', latest.html_url);
          });
        }

        if (listEl && typeof latest.body === 'string') {
          var bullets = latest.body
            .split(/\r?\n/)
            .map(function (line) { return line.trim(); })
            .filter(function (line) { return /^[-*]\s+/.test(line); })
            .map(function (line) { return line.replace(/^[-*]\s+/, '').replace(/[*_`]/g, ''); })
            .slice(0, 5);

          if (bullets.length >= 2) {
            listEl.innerHTML = '';
            bullets.forEach(function (text) {
              var li = document.createElement('li');
              li.innerHTML =
                '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' +
                  '<polyline points="20 6 9 17 4 12" />' +
                '</svg>' +
                '<span></span>';
              li.querySelector('span').textContent = text;
              listEl.appendChild(li);
            });
          }
        }
      })
      .catch(function () {
        // Keep static changelog and release fallback silently on network error or rate limit.
      });
  }

  /* ---- 4. Inside Perlica: Auto-Playing Looping Walkthrough ---- */
  function initShowcaseWalkthrough() {
    var appWindow = document.querySelector('[data-app-window]');
    if (!appWindow) {
      return;
    }

    var games = [
      {
        id: 'starfall',
        name: 'Starfall Horizon',
        initials: 'SH',
        coverClass: 'cover-starfall',
        source: 'Steam Library',
        state: 'installed',
        channel: 'Stable',
        version: 'v0.7.8',
        prevVersion: 'v0.7.7',
        upscaler: 'FSR 3.1 / FSR 4',
        frameGen: 'Off',
        showFps: false
      },
      {
        id: 'neon',
        name: 'Neon Drift 2088',
        initials: 'ND',
        coverClass: 'cover-neon',
        source: 'Steam Library',
        state: 'update',
        channel: 'Stable',
        version: 'v0.7.7',
        prevVersion: 'v0.7.6',
        upscaler: 'XeSS',
        frameGen: 'FSR frame generation',
        showFps: true
      },
      {
        id: 'ashen',
        name: 'Ashen Crown',
        initials: 'AC',
        coverClass: 'cover-ashen',
        source: 'Added from .exe',
        state: 'installed',
        channel: 'Stable',
        version: 'v0.7.8',
        prevVersion: 'v0.7.7',
        upscaler: 'XeSS',
        frameGen: 'Off',
        showFps: false
      },
      {
        id: 'solaris',
        name: 'Solaris Echo',
        initials: 'SE',
        coverClass: 'cover-solaris',
        source: 'Steam Library',
        state: 'not-installed',
        channel: 'Stable',
        version: null,
        prevVersion: null,
        upscaler: 'FSR 3.1 / FSR 4',
        frameGen: 'Off',
        showFps: false
      }
    ];

    var selectedId = 'starfall';
    var activeFilter = 'all';
    var toastTimer = null;
    var focusedEl = null;
    var isPlaying = true;
    var activeToken = 0;

    var tabButtons = appWindow.querySelectorAll('[data-win-tab]');
    var tabPanels = appWindow.querySelectorAll('[data-win-panel]');
    var beatPills = document.querySelectorAll('[data-beat]');
    var tourToggle = document.getElementById('tour-toggle');
    var progressFill = document.getElementById('showcase-progress-fill');
    var demoCursor = document.getElementById('showcase-cursor');
    var cursorRipple = document.getElementById('showcase-ripple');
    var scanBar = document.getElementById('mock-scan-bar');

    var gameGrid = document.getElementById('mock-game-grid');
    var attentionWrap = document.getElementById('mock-attention-wrap');
    var filterPills = appWindow.querySelectorAll('[data-filter]');
    var toastEl = document.getElementById('mock-toast');
    var toastText = document.getElementById('mock-toast-text');
    var toastClose = document.getElementById('mock-toast-close');

    var detailCover = document.getElementById('detail-cover');
    var detailName = document.getElementById('detail-name');
    var detailSource = document.getElementById('detail-source');
    var detailDot = document.getElementById('detail-status-dot');
    var detailStatusText = document.getElementById('detail-status-text');
    var detailVersion = document.getElementById('detail-version');
    var detailUpscalerFact = document.getElementById('detail-upscaler-fact');
    var detailPrimaryBtn = document.getElementById('detail-primary-btn');
    var detailSecondaryRow = document.getElementById('detail-secondary-row');
    var detailRollbackBtn = document.getElementById('detail-rollback-btn');
    var detailUninstallBtn = document.getElementById('detail-uninstall-btn');
    var channelBtns = appWindow.querySelectorAll('[data-channel]');
    var upscalerSelect = document.getElementById('mock-upscaler-select');
    var fgSelect = document.getElementById('mock-fg-select');
    var fpsToggle = document.getElementById('mock-fps-toggle');
    var slider = document.getElementById('mock-transparency');
    var sliderVal = document.getElementById('mock-transparency-val');

    function showToast(msg) {
      if (!toastEl || !toastText) {
        return;
      }
      toastText.textContent = msg;
      toastEl.hidden = false;
      if (toastTimer) {
        clearTimeout(toastTimer);
      }
      toastTimer = setTimeout(function () {
        toastEl.hidden = true;
      }, 3600);
    }

    function hideToast() {
      if (toastTimer) {
        clearTimeout(toastTimer);
        toastTimer = null;
      }
      if (toastEl) {
        toastEl.hidden = true;
      }
    }

    function switchWinTab(target) {
      tabButtons.forEach(function (btn) {
        var active = btn.dataset.winTab === target;
        btn.classList.toggle('is-active', active);
        btn.setAttribute('aria-selected', active ? 'true' : 'false');
      });
      tabPanels.forEach(function (panel) {
        var active = panel.dataset.winPanel === target;
        panel.classList.toggle('is-active', active);
        panel.hidden = !active;
      });
    }

    function setBeatActive(beatIndex) {
      beatPills.forEach(function (pill, idx) {
        var active = idx === beatIndex;
        pill.classList.toggle('is-active', active);
        pill.setAttribute('aria-selected', active ? 'true' : 'false');
      });
    }

    function setProgress(ratio) {
      if (progressFill) {
        progressFill.style.transform = 'scaleX(' + Math.max(0, Math.min(1, ratio)).toFixed(3) + ')';
      }
    }

    function setTransparencyPct(pct) {
      var clamped = Math.max(15, Math.min(90, Math.round(pct)));
      var alpha = (1 - (clamped / 100) * 0.72).toFixed(2);
      appWindow.style.setProperty('--mock-bg-alpha', alpha);
      if (slider) {
        slider.value = String(clamped);
      }
      if (sliderVal) {
        sliderVal.textContent = clamped + '%';
      }
    }

    function getGame(id) {
      return games.find(function (g) { return g.id === id; });
    }

    function getSelectedGame() {
      return getGame(selectedId) || games[0];
    }

    function renderFiltersAndAttention() {
      var installedCount = games.filter(function (g) { return g.state !== 'not-installed'; }).length;
      var updateCount = games.filter(function (g) { return g.state === 'update'; }).length;

      filterPills.forEach(function (pill) {
        var f = pill.dataset.filter;
        pill.classList.toggle('is-active', f === activeFilter);
        if (f === 'all') {
          pill.textContent = 'All (' + games.length + ')';
        } else if (f === 'installed') {
          pill.textContent = 'Installed (' + installedCount + ')';
        } else if (f === 'updates') {
          pill.textContent = 'Updates (' + updateCount + ')';
        }
      });

      if (attentionWrap) {
        var updateGame = games.find(function (g) { return g.state === 'update'; });
        attentionWrap.hidden = !updateGame;
      }
    }

    function renderGames() {
      if (!gameGrid) {
        return;
      }

      var filtered = games.filter(function (g) {
        if (activeFilter === 'installed') {
          return g.state !== 'not-installed';
        }
        if (activeFilter === 'updates') {
          return g.state === 'update';
        }
        return true;
      });

      gameGrid.innerHTML = '';
      filtered.forEach(function (g) {
        var card = document.createElement('button');
        card.type = 'button';
        card.dataset.gameId = g.id;
        card.className = 'game-card' + (g.id === selectedId ? ' is-selected' : '');
        card.setAttribute('aria-pressed', g.id === selectedId ? 'true' : 'false');

        var pillHtml = '';
        if (g.state === 'installed') {
          pillHtml = '<span class="game-status-pill pill-installed"><span class="pill-dot"></span>Installed</span>';
        } else if (g.state === 'update') {
          pillHtml = '<span class="game-status-pill pill-update"><span class="pill-dot"></span>Update</span>';
        }

        var subLine = g.state === 'not-installed'
          ? 'Not installed'
          : g.state === 'update'
            ? g.version + ' \u2192 v0.7.9'
            : g.channel + ' ' + g.version;

        card.innerHTML =
          '<div class="game-cover ' + g.coverClass + '">' +
            pillHtml +
            '<span class="game-cover-emblem" aria-hidden="true">' + g.initials + '</span>' +
          '</div>' +
          '<span class="game-card-title"></span>' +
          '<span class="game-card-sub"></span>';

        card.querySelector('.game-card-title').textContent = g.name;
        card.querySelector('.game-card-sub').textContent = subLine;

        card.addEventListener('click', function () {
          selectedId = g.id;
          renderGames();
          renderDetail();
        });

        gameGrid.appendChild(card);
      });
    }

    function renderDetail() {
      var g = getSelectedGame();
      if (!g) {
        return;
      }

      if (detailCover) {
        detailCover.className = 'detail-mini-cover ' + g.coverClass;
        detailCover.textContent = g.initials;
      }
      if (detailName) {
        detailName.textContent = g.name;
      }
      if (detailSource) {
        detailSource.textContent = g.source;
      }

      if (detailDot && detailStatusText) {
        detailDot.className = 'status-dot' +
          (g.state === 'update' ? ' is-update' : g.state === 'not-installed' ? ' is-none' : '');
        detailStatusText.textContent = g.state === 'update'
          ? 'Update ready (v0.7.9)'
          : g.state === 'not-installed'
            ? 'Ready to install'
            : 'Up to date';
      }

      if (detailVersion) {
        detailVersion.textContent = g.state === 'not-installed'
          ? 'Not installed'
          : g.channel + ' ' + g.version;
      }
      if (detailUpscalerFact) {
        detailUpscalerFact.textContent = g.upscaler;
      }

      if (detailPrimaryBtn) {
        if (g.state === 'not-installed') {
          detailPrimaryBtn.textContent = 'Install OptiScaler';
        } else if (g.state === 'update') {
          detailPrimaryBtn.textContent = 'Update to v0.7.9';
        } else {
          detailPrimaryBtn.textContent = g.channel === 'Stable' ? 'Switch to Nightly' : 'Switch to Stable';
        }
      }

      if (detailSecondaryRow) {
        detailSecondaryRow.style.display = g.state === 'not-installed' ? 'none' : 'grid';
      }
      if (detailRollbackBtn) {
        detailRollbackBtn.disabled = !g.prevVersion;
      }

      channelBtns.forEach(function (btn) {
        btn.classList.toggle('is-active', btn.dataset.channel === g.channel);
      });

      if (upscalerSelect) {
        upscalerSelect.value = g.upscaler;
      }
      if (fgSelect) {
        fgSelect.value = g.frameGen;
      }
      if (fpsToggle) {
        fpsToggle.checked = g.showFps;
      }
    }

    function clearFocus() {
      if (focusedEl) {
        focusedEl.classList.remove('demo-focus');
        focusedEl = null;
      }
    }

    function setFocus(el) {
      clearFocus();
      if (el) {
        focusedEl = el;
        focusedEl.classList.add('demo-focus');
      }
    }

    function moveCursorTo(el, ratioX, ratioY) {
      if (!demoCursor || !el) {
        return;
      }
      var winRect = appWindow.getBoundingClientRect();
      var elRect = el.getBoundingClientRect();
      if (elRect.width === 0 && elRect.height === 0) {
        return;
      }
      var rx = typeof ratioX === 'number' ? ratioX : 0.5;
      var ry = typeof ratioY === 'number' ? ratioY : 0.5;
      var x = (elRect.left - winRect.left) + elRect.width * rx - 5;
      var y = (elRect.top - winRect.top) + elRect.height * ry - 4;
      demoCursor.style.opacity = '1';
      demoCursor.style.transform = 'translate3d(' + x.toFixed(1) + 'px, ' + y.toFixed(1) + 'px, 0)';
    }

    function triggerClickEffect(el) {
      if (el) {
        setFocus(el);
      }
      if (demoCursor) {
        demoCursor.classList.add('is-clicking');
        setTimeout(function () {
          demoCursor.classList.remove('is-clicking');
        }, 180);
      }
      if (cursorRipple) {
        cursorRipple.classList.remove('is-burst');
        void cursorRipple.offsetWidth;
        cursorRipple.classList.add('is-burst');
      }
    }

    function wait(ms, token) {
      return new Promise(function (resolve) {
        setTimeout(function () {
          resolve(token === activeToken && isPlaying);
        }, ms);
      });
    }

    function resetDemoData() {
      var solaris = getGame('solaris');
      if (solaris) {
        solaris.state = 'not-installed';
        solaris.channel = 'Stable';
        solaris.version = null;
        solaris.prevVersion = null;
      }
      var ashen = getGame('ashen');
      if (ashen) {
        ashen.state = 'installed';
        ashen.channel = 'Stable';
        ashen.version = 'v0.7.8';
        ashen.prevVersion = 'v0.7.7';
        ashen.upscaler = 'XeSS';
        ashen.frameGen = 'Off';
        ashen.showFps = false;
      }
      activeFilter = 'all';
      selectedId = 'starfall';
      setTransparencyPct(62);
      hideToast();
      switchWinTab('library');
      renderFiltersAndAttention();
      renderGames();
      renderDetail();
    }

    async function runWalkthroughFrom(startBeat) {
      activeToken += 1;
      var token = activeToken;
      var beat = startBeat || 0;

      while (token === activeToken && isPlaying) {
        /* ---- Beat 0: Discover ---- */
        if (beat <= 0) {
          setBeatActive(0);
          setProgress(0.08);
          resetDemoData();

          var rescanEl = document.getElementById('mock-rescan');
          moveCursorTo(rescanEl, 0.5, 0.55);
          if (!(await wait(700, token))) return;

          triggerClickEffect(rescanEl);
          if (scanBar) {
            scanBar.classList.add('is-scanning');
          }
          setProgress(0.18);
          if (!(await wait(850, token))) return;
          if (scanBar) {
            scanBar.classList.remove('is-scanning');
          }

          var solarisCard = appWindow.querySelector('[data-game-id="solaris"]');
          moveCursorTo(solarisCard, 0.5, 0.45);
          if (!(await wait(680, token))) return;

          triggerClickEffect(solarisCard);
          selectedId = 'solaris';
          renderGames();
          renderDetail();
          setFocus(appWindow.querySelector('[data-game-id="solaris"]'));
          setProgress(0.26);
          if (!(await wait(650, token))) return;
        }

        /* ---- Beat 1: 2-Click Install ---- */
        if (beat <= 1) {
          setBeatActive(1);
          switchWinTab('library');
          var solaris = getGame('solaris');
          if (solaris) {
            solaris.state = 'not-installed';
            solaris.version = null;
            solaris.prevVersion = null;
          }
          selectedId = 'solaris';
          renderFiltersAndAttention();
          renderGames();
          renderDetail();
          setProgress(0.36);

          moveCursorTo(detailPrimaryBtn, 0.5, 0.5);
          setFocus(detailPrimaryBtn);
          if (!(await wait(760, token))) return;

          triggerClickEffect(detailPrimaryBtn);
          if (solaris) {
            solaris.state = 'installed';
            solaris.channel = 'Stable';
            solaris.version = 'v0.7.9';
            solaris.prevVersion = null;
          }
          renderFiltersAndAttention();
          renderGames();
          renderDetail();
          setFocus(document.getElementById('detail-status-card'));
          showToast('Installed in Solaris Echo \u00B7 Press Insert in-game');
          setProgress(0.5);
          if (!(await wait(1450, token))) return;
        }

        /* ---- Beat 2: Switch & Tune ---- */
        if (beat <= 2) {
          setBeatActive(2);
          switchWinTab('library');
          var ashenCard = appWindow.querySelector('[data-game-id="ashen"]');
          moveCursorTo(ashenCard, 0.5, 0.45);
          if (!(await wait(650, token))) return;

          triggerClickEffect(ashenCard);
          selectedId = 'ashen';
          renderGames();
          renderDetail();
          setFocus(appWindow.querySelector('[data-game-id="ashen"]'));
          setProgress(0.58);
          if (!(await wait(600, token))) return;

          var nightlyBtn = appWindow.querySelector('[data-channel="Nightly"]');
          moveCursorTo(nightlyBtn, 0.5, 0.5);
          if (!(await wait(640, token))) return;

          triggerClickEffect(nightlyBtn);
          var ashen = getGame('ashen');
          if (ashen) {
            ashen.prevVersion = ashen.version;
            ashen.channel = 'Nightly';
            ashen.version = '2026-12-06';
            ashen.upscaler = 'FSR 3.1 / FSR 4';
            ashen.frameGen = 'FSR frame generation';
          }
          renderGames();
          renderDetail();
          setFocus(nightlyBtn);
          setProgress(0.67);
          if (!(await wait(680, token))) return;

          moveCursorTo(fpsToggle, 0.5, 0.5);
          if (!(await wait(640, token))) return;

          triggerClickEffect(fpsToggle);
          if (ashen) {
            ashen.showFps = true;
          }
          renderDetail();
          setFocus(fpsToggle ? fpsToggle.parentElement : null);
          showToast('Switched to Nightly \u00B7 Settings kept');
          setProgress(0.75);
          if (!(await wait(1350, token))) return;
        }

        /* ---- Beat 3: Acrylic Transparency ---- */
        setBeatActive(3);
        var settingsTab = appWindow.querySelector('[data-win-tab="settings"]');
        moveCursorTo(settingsTab, 0.5, 0.5);
        if (!(await wait(660, token))) return;

        triggerClickEffect(settingsTab);
        hideToast();
        switchWinTab('settings');
        setProgress(0.82);
        if (!(await wait(520, token))) return;

        setTransparencyPct(24);
        moveCursorTo(slider, 0.14, 0.5);
        setFocus(slider ? slider.closest('.settings-card') : null);
        if (!(await wait(580, token))) return;

        triggerClickEffect(slider ? slider.closest('.settings-card') : null);
        var steps = [34, 48, 64, 78, 84];
        for (var i = 0; i < steps.length; i++) {
          var pct = steps[i];
          var ratioX = (pct - 15) / 75;
          setTransparencyPct(pct);
          moveCursorTo(slider, ratioX, 0.5);
          setProgress(0.84 + (i + 1) * 0.032);
          if (!(await wait(300, token))) return;
        }

        if (!(await wait(1250, token))) return;
        clearFocus();
        beat = 0;
      }
    }

    function updateToggleUi() {
      if (!tourToggle) {
        return;
      }
      tourToggle.textContent = isPlaying ? 'Pause' : 'Play';
      tourToggle.setAttribute('aria-pressed', isPlaying ? 'true' : 'false');
    }

    function pauseTour() {
      if (!isPlaying) {
        return;
      }
      isPlaying = false;
      activeToken += 1;
      clearFocus();
      if (scanBar) {
        scanBar.classList.remove('is-scanning');
      }
      if (demoCursor) {
        demoCursor.style.opacity = '0';
      }
      updateToggleUi();
    }

    function resumeTour(fromBeat) {
      isPlaying = true;
      updateToggleUi();
      runWalkthroughFrom(typeof fromBeat === 'number' ? fromBeat : 0);
    }

    /* Manual interaction handlers */
    appWindow.addEventListener('pointerdown', function (e) {
      if (e.isTrusted && isPlaying) {
        pauseTour();
      }
    });

    if (tourToggle) {
      tourToggle.addEventListener('click', function () {
        if (isPlaying) {
          pauseTour();
        } else {
          resumeTour(0);
        }
      });
    }

    beatPills.forEach(function (pill) {
      pill.addEventListener('click', function () {
        var idx = Number(pill.dataset.beat || 0);
        resumeTour(idx);
      });
    });

    tabButtons.forEach(function (btn) {
      btn.addEventListener('click', function () {
        switchWinTab(btn.dataset.winTab);
      });
    });

    filterPills.forEach(function (pill) {
      pill.addEventListener('click', function () {
        activeFilter = pill.dataset.filter;
        renderFiltersAndAttention();
        renderGames();
      });
    });

    if (detailPrimaryBtn) {
      detailPrimaryBtn.addEventListener('click', function () {
        var g = getSelectedGame();
        if (g.state === 'not-installed') {
          g.state = 'installed';
          g.version = g.channel === 'Nightly' ? '2026-12-06' : 'v0.7.9';
          g.prevVersion = null;
          showToast('Installed in ' + g.name + '. Press Insert in-game.');
        } else if (g.state === 'update') {
          g.prevVersion = g.version;
          g.version = 'v0.7.9';
          g.channel = 'Stable';
          g.state = 'installed';
          showToast('Updated ' + g.name + ' to Stable v0.7.9.');
        } else {
          g.prevVersion = g.version;
          g.channel = g.channel === 'Stable' ? 'Nightly' : 'Stable';
          g.version = g.channel === 'Nightly' ? '2026-12-06' : 'v0.7.9';
          showToast('Switched ' + g.name + ' to ' + g.channel + ' (' + g.version + ').');
        }
        renderFiltersAndAttention();
        renderGames();
        renderDetail();
      });
    }

    if (detailRollbackBtn) {
      detailRollbackBtn.addEventListener('click', function () {
        var g = getSelectedGame();
        if (!g.prevVersion) {
          return;
        }
        var current = g.version;
        g.version = g.prevVersion;
        g.prevVersion = current;
        g.channel = g.version.indexOf('2026-') === 0 ? 'Nightly' : 'Stable';
        g.state = 'installed';
        renderFiltersAndAttention();
        renderGames();
        renderDetail();
        showToast('Rolled ' + g.name + ' back to ' + g.channel + ' ' + g.version + '.');
      });
    }

    if (detailUninstallBtn) {
      detailUninstallBtn.addEventListener('click', function () {
        var g = getSelectedGame();
        g.state = 'not-installed';
        g.version = null;
        g.prevVersion = null;
        renderFiltersAndAttention();
        renderGames();
        renderDetail();
        showToast('Removed from ' + g.name + '. Game folder restored.');
      });
    }

    channelBtns.forEach(function (btn) {
      btn.addEventListener('click', function () {
        var g = getSelectedGame();
        g.channel = btn.dataset.channel;
        if (g.state !== 'not-installed') {
          g.prevVersion = g.version;
          g.version = g.channel === 'Nightly' ? '2026-12-06' : 'v0.7.9';
          g.state = 'installed';
          showToast('Switched ' + g.name + ' to ' + g.channel + ' (' + g.version + ').');
        }
        renderFiltersAndAttention();
        renderGames();
        renderDetail();
      });
    });

    if (upscalerSelect) {
      upscalerSelect.addEventListener('change', function () {
        var g = getSelectedGame();
        g.upscaler = upscalerSelect.value;
        renderDetail();
        showToast('Saved upscaler (' + g.upscaler + ').');
      });
    }

    if (fgSelect) {
      fgSelect.addEventListener('change', function () {
        var g = getSelectedGame();
        g.frameGen = fgSelect.value;
        showToast('Updated frame generation for ' + g.name + '.');
      });
    }

    if (fpsToggle) {
      fpsToggle.addEventListener('change', function () {
        var g = getSelectedGame();
        g.showFps = fpsToggle.checked;
        showToast((g.showFps ? 'Enabled' : 'Disabled') + ' FPS counter.');
      });
    }

    var attentionUpdateBtn = document.getElementById('mock-attention-update');
    if (attentionUpdateBtn) {
      attentionUpdateBtn.addEventListener('click', function () {
        var neon = getGame('neon');
        if (!neon) {
          return;
        }
        neon.prevVersion = neon.version;
        neon.version = 'v0.7.9';
        neon.channel = 'Stable';
        neon.state = 'installed';
        selectedId = neon.id;
        renderFiltersAndAttention();
        renderGames();
        renderDetail();
        showToast('Updated Neon Drift 2088 to Stable v0.7.9.');
      });
    }

    var rescanBtn = document.getElementById('mock-rescan');
    if (rescanBtn && scanBar) {
      rescanBtn.addEventListener('click', function () {
        scanBar.classList.add('is-scanning');
        setTimeout(function () {
          scanBar.classList.remove('is-scanning');
          showToast('Scanned Steam \u00B7 ' + games.length + ' games ready.');
        }, 700);
      });
    }

    var addGameBtn = document.getElementById('mock-add-game');
    if (addGameBtn) {
      addGameBtn.addEventListener('click', function () {
        showToast('Tip: Drop any game\u2019s .exe onto Perlica to add it.');
      });
    }

    if (toastClose && toastEl) {
      toastClose.addEventListener('click', hideToast);
    }

    var homeOpenLib = document.getElementById('home-open-library');
    if (homeOpenLib) {
      homeOpenLib.addEventListener('click', function () {
        switchWinTab('library');
      });
    }

    var homeCheckBtn = document.getElementById('home-check-updates');
    var homeCheckStatus = document.getElementById('home-check-status');
    if (homeCheckBtn && homeCheckStatus) {
      homeCheckBtn.addEventListener('click', function () {
        homeCheckStatus.textContent = 'Checking\u2026';
        setTimeout(function () {
          homeCheckStatus.textContent = 'All caught up \u00B7 checked just now';
        }, 450);
      });
    }

    if (slider) {
      slider.addEventListener('input', function () {
        setTransparencyPct(Number(slider.value));
      });
    }

    renderFiltersAndAttention();
    renderGames();
    renderDetail();
    updateToggleUi();

    /* Start auto-playing walkthrough right after preloader finishes */
    setTimeout(function () {
      if (isPlaying) {
        runWalkthroughFrom(0);
      }
    }, 1150);
  }

  /* ---- 5. Standard Smooth Anchor Links & Simple Reveals ---- */
  function initStandardHelpers() {
    document.querySelectorAll('a[href^="#"]').forEach(function (link) {
      link.addEventListener('click', function (e) {
        var id = link.getAttribute('href').slice(1);
        var target = id ? document.getElementById(id) : null;
        if (!target) {
          return;
        }
        e.preventDefault();
        var y = target.getBoundingClientRect().top + window.scrollY;
        if (id !== 'hero' && id !== 'top') {
          y -= 76;
        }
        window.scrollTo({ top: Math.max(0, y), behavior: 'smooth' });
      });
    });

    var revealItems = Array.prototype.slice.call(document.querySelectorAll('.reveal-item'));
    if (!('IntersectionObserver' in window) || !revealItems.length) {
      return;
    }

    revealItems.forEach(function (el) {
      el.classList.add('is-waiting');
    });

    var observer = new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        if (entry.isIntersecting) {
          entry.target.classList.remove('is-waiting');
          entry.target.classList.add('is-revealed');
          observer.unobserve(entry.target);
        }
      });
    }, { threshold: 0.12 });

    revealItems.forEach(function (el) {
      observer.observe(el);
    });
  }

  /* ---- 7. Looping Step 3 Live FPS Counter ---- */
  function initLoopingFpsCounter() {
    var fpsEl = document.getElementById('step-fps-val');
    if (!fpsEl) {
      return;
    }
    var cycleMs = 3600;
    var start = performance.now();

    function step(now) {
      var t = ((now - start) % cycleMs) / cycleMs;
      var val = 60;
      if (t < 0.15) {
        val = 60;
      } else if (t < 0.65) {
        var k = (t - 0.15) / 0.5;
        var eased = 1 - Math.pow(1 - k, 3);
        val = Math.round(60 + eased * 58);
      } else if (t < 0.88) {
        val = 118;
      } else {
        var back = (t - 0.88) / 0.12;
        val = Math.round(118 - back * 58);
      }
      fpsEl.textContent = String(val);
      requestAnimationFrame(step);
    }

    requestAnimationFrame(step);
  }

  /* ---- 7. Random Meme Ko-fi Label ---- */
  function initKofiMemeLabel() {
    var labelEl = document.getElementById('kofi-meme-label');
    if (!labelEl) {
      return;
    }
    var labels = [
      'Buy me API tokens',
      'Claude adoption cost',
      'Fund my token addiction',
      'Feed the context window',
      'Pay the AI rent',
      'Sponsor my caffeine & tokens',
      'Chip in for Claude adoption',
      'Keep the tokens flowing'
    ];
    var pick = labels[Math.floor(Math.random() * labels.length)];
    labelEl.textContent = pick;
  }

  initThemeToggle();
  initPreloader();
  initReleaseHydration();
  initShowcaseWalkthrough();
  initStandardHelpers();
  initLoopingFpsCounter();
  initKofiMemeLabel();
})();
