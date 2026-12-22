/* =========================================================
   丛雨 AI 桌宠 · 官方介绍与下载页
   交互：首屏逐帧动画 / 模拟对话 / 换装与表情 / 复制 / 导航
   ========================================================= */
(function () {
  'use strict';

  const $ = (selector, scope = document) => scope.querySelector(selector);
  const $$ = (selector, scope = document) => Array.from(scope.querySelectorAll(selector));
  const REDUCED_MOTION = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  const wait = (ms) => new Promise((resolve) => window.setTimeout(resolve, ms));

  const icon = (name, extraClass = '') =>
    `<svg class="icon ${extraClass}" aria-hidden="true"><use href="#i-${name}"></use></svg>`;

  /* ---------------------------------------------------------
     1. 顶部导航、滚动状态、移动端下载条
     --------------------------------------------------------- */
  function initNavigation() {
    const header = $('#site-header');
    const menuToggle = $('#menu-toggle');
    const mobileMenu = $('#mobile-menu');
    const mobileBar = $('#mobile-download-bar');
    const hero = $('#top');
    const downloadSection = $('#download');
    const navLinks = $$('.nav-link');

    function setMenu(open) {
      if (!menuToggle || !mobileMenu) return;
      menuToggle.setAttribute('aria-expanded', String(open));
      menuToggle.setAttribute('aria-label', open ? '关闭导航菜单' : '打开导航菜单');
      mobileMenu.classList.toggle('is-open', open);
      document.body.classList.toggle('menu-open', open);
    }

    if (menuToggle && mobileMenu) {
      menuToggle.addEventListener('click', () => {
        setMenu(menuToggle.getAttribute('aria-expanded') !== 'true');
      });

      $$('.mobile-link, .mobile-cta', mobileMenu).forEach((link) => {
        link.addEventListener('click', () => setMenu(false));
      });

      document.addEventListener('click', (event) => {
        if (menuToggle.getAttribute('aria-expanded') !== 'true') return;
        if (mobileMenu.contains(event.target) || menuToggle.contains(event.target)) return;
        setMenu(false);
      });
    }

    document.addEventListener('keydown', (event) => {
      if (event.key === 'Escape' && menuToggle && menuToggle.getAttribute('aria-expanded') === 'true') {
        setMenu(false);
        menuToggle.focus();
      }
    });

    let ticking = false;

    function updateOnScroll() {
      const scrollY = window.scrollY || window.pageYOffset;

      if (header) {
        header.classList.toggle('is-scrolled', scrollY > 24);
      }

      if (mobileBar && hero && downloadSection) {
        const heroRect = hero.getBoundingClientRect();
        const downloadRect = downloadSection.getBoundingClientRect();
        const passedHero = heroRect.bottom < window.innerHeight * 0.52;
        const downloadInView = downloadRect.top < window.innerHeight * 0.9 && downloadRect.bottom > 0;
        const show = passedHero && !downloadInView;

        mobileBar.classList.toggle('is-visible', show);
        mobileBar.setAttribute('aria-hidden', String(!show));
        if ('inert' in mobileBar) mobileBar.inert = !show;
      }

      ticking = false;
    }

    function requestScrollUpdate() {
      if (ticking) return;
      ticking = true;
      window.requestAnimationFrame(updateOnScroll);
    }

    window.addEventListener('scroll', requestScrollUpdate, { passive: true });
    window.addEventListener('resize', requestScrollUpdate);
    if (mobileBar && 'inert' in mobileBar) mobileBar.inert = true;
    updateOnScroll();

    // 当前所在区块高亮
    if ('IntersectionObserver' in window && navLinks.length) {
      const sectionMap = new Map();
      navLinks.forEach((link) => {
        const id = (link.getAttribute('href') || '').replace('#', '');
        const section = document.getElementById(id);
        if (section) sectionMap.set(section, link);
      });

      const activeObserver = new IntersectionObserver(
        (entries) => {
          entries.forEach((entry) => {
            if (!entry.isIntersecting) return;
            navLinks.forEach((link) => link.classList.remove('is-active'));
            const link = sectionMap.get(entry.target);
            if (link) link.classList.add('is-active');
          });
        },
        { rootMargin: '-42% 0px -52% 0px', threshold: 0 }
      );

      sectionMap.forEach((_link, section) => activeObserver.observe(section));
    }
  }

  /* ---------------------------------------------------------
     2. 首屏逐帧动画
     --------------------------------------------------------- */
  function initHeroAnimation() {
    const visual = $('#hero-visual');
    const layers = [$('#hero-frame-a'), $('#hero-frame-b')];
    const bubble = $('#hero-bubble');
    const bubbleText = $('#hero-bubble-text');
    const pauseBtn = $('#hero-pause');
    const pauseLabel = $('#hero-pause-label');

    if (!layers[0] || !layers[1] || !pauseBtn || !pauseLabel) return;

    const base = 'assets/images/characters/shendao/';
    const heroFrames = [
      { src: base + 'normal.png', alt: '丛雨，神道服，平静表情', dur: 2300, line: '哼，又来找我帮忙？' },
      { src: 'assets/images/hero/blink-half.png', alt: '丛雨眨眼', dur: 110 },
      { src: 'assets/images/hero/blink-closed.png', alt: '丛雨闭眼', dur: 150 },
      { src: base + 'normal.png', alt: '丛雨，神道服，平静表情', dur: 1500, line: '哼，又来找我帮忙？' },
      { src: base + 'happy.png', alt: '丛雨，开心表情', dur: 1100, line: '这种事，交给我就好。' },
      { src: 'assets/images/hero/wave-1.png', alt: '丛雨挥手', dur: 360, line: '先点一下下载嘛。' },
      { src: 'assets/images/hero/wave-2.png', alt: '丛雨挥手', dur: 360 },
      { src: 'assets/images/hero/wave-1.png', alt: '丛雨挥手', dur: 360 },
      { src: 'assets/images/hero/wave-2.png', alt: '丛雨挥手', dur: 420, line: '先点一下下载嘛。' },
      { src: base + 'happy.png', alt: '丛雨，开心表情', dur: 900 },
      { src: base + 'normal.png', alt: '丛雨，神道服，平静表情', dur: 1700, line: '哼，又来找我帮忙？' },
      { src: 'assets/images/hero/greet.png', alt: '丛雨打招呼', dur: 1300, line: '欢迎回来，今天想做什么？' },
      { src: base + 'normal.png', alt: '丛雨，神道服，平静表情', dur: 1400, line: '哼，又来找我帮忙？' },
      { src: 'assets/images/hero/heart.png', alt: '丛雨比心', dur: 1400, line: '才、才不是特意为你换的……' },
      { src: base + 'happy.png', alt: '丛雨，开心表情', dur: 1000, line: '……喜欢就好。' },
      { src: base + 'normal.png', alt: '丛雨，神道服，平静表情', dur: 1800, line: '哼，又来找我帮忙？' }
    ];

    // 预加载所有帧，避免第一次切换时闪烁
    const preloaded = new Set();
    heroFrames.forEach((frame) => {
      if (preloaded.has(frame.src)) return;
      preloaded.add(frame.src);
      const img = new Image();
      img.src = frame.src;
    });

    let currentIndex = 0;
    let activeLayer = 0;
    let paused = REDUCED_MOTION;
    let timer = null;

    function updatePauseButton() {
      pauseBtn.setAttribute('aria-pressed', String(paused));
      pauseBtn.setAttribute('aria-label', paused ? '播放角色动画' : '暂停角色动画');
      pauseLabel.textContent = paused ? '播放动画' : '暂停动画';
    }

    function updateBubble(text) {
      if (!text || !bubbleText || bubbleText.textContent === text) return;
      bubbleText.textContent = text;
      if (!REDUCED_MOTION && bubbleText.animate) {
        bubbleText.animate(
          [
            { opacity: 0, transform: 'translateY(4px)' },
            { opacity: 1, transform: 'translateY(0)' }
          ],
          { duration: 200, easing: 'ease-out' }
        );
      }
    }

    function showFrame(frame) {
      const nextIndex = 1 - activeLayer;
      const next = layers[nextIndex];
      const prev = layers[activeLayer];

      next.src = frame.src;
      next.alt = frame.alt || '丛雨逐帧动画';
      next.removeAttribute('aria-hidden');
      next.classList.add('is-active');
      prev.classList.remove('is-active');
      prev.setAttribute('aria-hidden', 'true');
      activeLayer = nextIndex;

      updateBubble(frame.line);
    }

    function scheduleNext() {
      window.clearTimeout(timer);
      if (paused) return;
      const frame = heroFrames[currentIndex];
      timer = window.setTimeout(() => {
        currentIndex = (currentIndex + 1) % heroFrames.length;
        showFrame(heroFrames[currentIndex]);
        scheduleNext();
      }, frame.dur);
    }

    pauseBtn.addEventListener('click', () => {
      paused = !paused;
      updatePauseButton();
      if (paused) {
        window.clearTimeout(timer);
      } else {
        scheduleNext();
      }
    });

    updatePauseButton();
    if (!paused) scheduleNext();

    // 鼠标视差
    if (visual && !REDUCED_MOTION) {
      let rafId = null;
      visual.addEventListener('pointermove', (event) => {
        if (event.pointerType === 'touch' || rafId) return;
        const rect = visual.getBoundingClientRect();
        const px = ((event.clientX - rect.left) / rect.width - 0.5) * 2;
        const py = ((event.clientY - rect.top) / rect.height - 0.5) * 2;
        rafId = window.requestAnimationFrame(() => {
          visual.style.setProperty('--px', px.toFixed(3));
          visual.style.setProperty('--py', py.toFixed(3));
          rafId = null;
        });
      });
      visual.addEventListener('pointerleave', () => {
        visual.style.setProperty('--px', '0');
        visual.style.setProperty('--py', '0');
      });
    }
  }

  /* ---------------------------------------------------------
     3. 互动演示
     --------------------------------------------------------- */
  function initDemo() {
    const viewport = $('#demo-viewport');
    const chatLog = $('#demo-chat');
    const chatStatus = $('.chat-status');
    const statusText = $('#chat-status-text');
    const commandButtons = $$('.command-btn');
    const commandPanel = $('.command-panel');

    if (!viewport || !chatLog || !statusText) return;

    const avatarImg = 'assets/images/characters/shendao/happy.png';
    const glyphPlay = '<svg class="glyph" viewBox="0 0 24 24" aria-hidden="true"><path d="M8 5.5 19 12 8 18.5v-13Z" fill="currentColor"/></svg>';
    const glyphPrev = '<svg class="glyph" viewBox="0 0 24 24" aria-hidden="true"><path d="M7 5v14M18 5l-9 7 9 7V5Z" fill="currentColor"/></svg>';
    const glyphNext = '<svg class="glyph" viewBox="0 0 24 24" aria-hidden="true"><path d="M17 5v14M6 5l9 7-9 7V5Z" fill="currentColor"/></svg>';
    const browserBar = (url, badge) => `
      <div class="sim-browser-bar">
        <span class="win-dots"><i></i><i></i><i></i></span>
        <span class="sim-url">${icon('lock')}${url}</span>
        <span class="sim-badge">${badge}</span>
      </div>`;

    const viewports = {
      yuzu: () => `
        <div class="sim-window sim-browser">
          ${browserBar('yuzusoft.com', '已打开')}
          <div class="sim-browser-page yuzu-page">
            <div class="yuzu-nav">
              <span class="yuzu-logo">YUZUSOFT</span>
              <span>首页 / 作品 / 角色 / 最新消息</span>
            </div>
            <div class="yuzu-main">
              <div>
                <span class="yuzu-kicker">OFFICIAL WEBSITE</span>
                <h4 class="yuzu-title">柚子社官网</h4>
                <p class="yuzu-sub">已经为你打开，慢慢看吧。</p>
                <div class="yuzu-tags"><span>作品一览</span><span>角色介绍</span><span>最新情报</span></div>
              </div>
              <div class="yuzu-emblem" aria-hidden="true"><span>Y</span></div>
            </div>
            <div class="yuzu-strip">
              <span>新作情报更新中</span>
              <span>官方作品站</span>
              <span>已通过 Playwright 打开</span>
            </div>
          </div>
        </div>`,

      music: () => `
        <div class="sim-window sim-browser">
          ${browserBar('youtube.com · 周杰伦', '正在播放')}
          <div class="sim-browser-page music-page">
            <div class="music-main">
              <div class="album" aria-hidden="true">
                <svg class="icon" viewBox="0 0 24 24"><path d="M9 18V6l10-2v12"/><circle cx="6.5" cy="18" r="2.5"/><circle cx="16.5" cy="16" r="2.5"/></svg>
              </div>
              <div class="music-info">
                <span class="music-kicker">NOW PLAYING</span>
                <h4>晴天</h4>
                <p>周杰伦 · 叶惠美</p>
                <div class="music-progress" aria-hidden="true"><i></i></div>
                <div class="music-times"><span>01:12</span><span>04:29</span></div>
                <div class="music-controls" aria-hidden="true">
                  <span class="music-ctrl">${glyphPrev}</span>
                  <span class="music-ctrl is-play">${glyphPlay}</span>
                  <span class="music-ctrl">${glyphNext}</span>
                </div>
              </div>
              <div class="equalizer" aria-hidden="true"><i></i><i></i><i></i><i></i><i></i></div>
            </div>
            <aside class="music-side" aria-hidden="true">
              <span>接下来播放</span>
              <div class="queue-item is-on"><i></i><div><strong>晴天</strong><small>周杰伦</small></div></div>
              <div class="queue-item"><i></i><div><strong>七里香</strong><small>周杰伦</small></div></div>
              <div class="queue-item"><i></i><div><strong>稻香</strong><small>周杰伦</small></div></div>
            </aside>
          </div>
        </div>`,

      weather: () => `
        <div class="sim-window sim-browser">
          ${browserBar('搜索 · 天气', '搜索结果')}
          <div class="sim-browser-page weather-page">
            <div class="weather-search">
              <svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><circle cx="11" cy="11" r="6.5"/><path d="m16 16 4.5 4.5"/></svg>
              <span>今天天气</span>
            </div>
            <div class="weather-card">
              <div class="weather-icon" aria-hidden="true"><span class="sun"></span><span class="cloud"></span></div>
              <div class="weather-main">
                <span class="weather-kicker">本地 · 实时天气</span>
                <h4>多云转晴</h4>
                <p>22°C<span>体感舒适</span></p>
              </div>
              <div class="weather-stats">
                <div><small>降水</small><strong>10%</strong></div>
                <div><small>湿度</small><strong>58%</strong></div>
                <div><small>风力</small><strong>2 级</strong></div>
              </div>
            </div>
          </div>
        </div>`,

      screen: () => `
        <div class="screen-page">
          <div class="screen-icons" aria-hidden="true"><span></span><span></span><span></span><span></span></div>
          <div class="fake-window" aria-hidden="true">
            <div class="fake-title"><i></i><i></i><i></i><span>季度报表.xlsx</span></div>
            <div class="fake-toolbar"><span></span><span></span><span></span></div>
            <div class="fake-chart">
              <i style="height:42%"></i><i style="height:68%"></i><i style="height:54%"></i>
              <i style="height:86%"></i><i style="height:62%"></i><i style="height:96%"></i>
            </div>
            <div class="fake-rows"><span></span><span></span><span></span></div>
          </div>
          <span class="scan-line" aria-hidden="true"></span>
          <div class="scan-chip"><i></i>正在分析屏幕</div>
          <div class="roast-bubble">
            <span>吐槽</span>
            <p>桌面挺整齐的嘛。不过右下角那个窗口，是在摸鱼吧？</p>
          </div>
        </div>`,

      notepad: () => `
        <div class="notepad-page">
          <div class="np-window">
            <div class="np-titlebar">
              <span class="np-ico" aria-hidden="true"></span>
              <span>记事本</span>
              <span class="np-win" aria-hidden="true"><i></i><i></i><i></i></span>
            </div>
            <div class="np-menu" aria-hidden="true"><span>文件</span><span>编辑</span><span>查看</span></div>
            <div class="np-body">
              <p>待办：</p>
              <p>1. 把今天的事做完</p>
              <p>2. 别让丛雨等太久<span class="caret" aria-hidden="true"></span></p>
            </div>
            <div class="np-status">第 3 行，第 12 列 · UTF-8</div>
          </div>
        </div>`,

      cpu: () => `
        <div class="metric-page">
          <div class="gauge" style="--val:32">
            <div class="gauge-inner"><strong>32<small>%</small></strong><span>CPU 占用</span></div>
          </div>
          <div class="metric-side">
            <div class="metric-head">
              <span>实时负载</span>
              <span class="metric-live"><i></i>运行良好</span>
            </div>
            <div class="bars" aria-hidden="true">
              <i style="--h:38%"></i><i style="--h:56%"></i><i style="--h:44%"></i><i style="--h:72%"></i>
              <i style="--h:50%"></i><i style="--h:34%"></i><i style="--h:64%"></i><i style="--h:46%"></i>
              <i style="--h:30%"></i><i style="--h:52%"></i><i style="--h:40%"></i><i style="--h:28%"></i>
            </div>
            <div class="metric-chips"><span>内存 58%</span><span>GPU 12%</span><span>进程 86</span></div>
          </div>
        </div>`,

      disk: () => `
        <div class="metric-page disk-page">
          <div class="gauge is-gold" style="--val:66">
            <div class="gauge-inner"><strong>86.4<small>GB</small></strong><span>C 盘可用</span></div>
          </div>
          <div class="disk-panel">
            <div class="metric-head">
              <span>C 盘空间</span>
              <span class="metric-live is-gold"><i></i>空间充足</span>
            </div>
            <div class="disk-big-row">
              <span>C:</span><div class="disk-meter"><i style="width:66%"></i></div><em>已用 66%</em>
            </div>
            <div class="disk-sub"><span>D:</span><div class="disk-meter is-mint"><i style="width:41%"></i></div><em>41%</em></div>
            <div class="disk-sub"><span>E:</span><div class="disk-meter is-mint"><i style="width:24%"></i></div><em>24%</em></div>
            <div class="disk-sub"><span>F:</span><div class="disk-meter is-mint"><i style="width:78%"></i></div><em>78%</em></div>
            <p class="disk-tip">系统盘还剩 86.4 GB，日常使用足够了。别什么都往桌面堆就行。</p>
          </div>
        </div>`,

      todoMeeting: () => `
        <div class="todo-page">
          <div class="reminder-card">
            <span class="reminder-ico">${icon('bell')}</span>
            <div class="reminder-main">
              <span class="reminder-kicker">明天 · 15:00</span>
              <h4>开会</h4>
              <div class="reminder-tags"><span>提前提醒</span><span>待办 +1</span></div>
            </div>
            <span class="reminder-check">${icon('check')}</span>
          </div>
          <span class="todo-float">已加入待办清单</span>
        </div>`,

      todoStove: () => `
        <div class="todo-page is-countdown">
          <div class="reminder-card">
            <span class="reminder-ico is-gold">${icon('bell')}</span>
            <div class="reminder-main">
              <span class="reminder-kicker">半小时后 · 到点通知</span>
              <h4>关火提醒</h4>
              <div class="countdown">00:29:59</div>
              <div class="reminder-tags"><span>弹窗通知</span><span>右键菜单可管理</span></div>
            </div>
          </div>
        </div>`
    };

    const commands = {
      'browser-yuzu': {
        prompt: '打开柚子社官网',
        loading: '正在调用 Playwright 打开浏览器',
        reply: '哼，柚子社官网是吧？已经帮你打开了，自己看。',
        viewport: viewports.yuzu()
      },
      'browser-music': {
        prompt: '帮我播放周杰伦的歌',
        loading: '正在打开浏览器并播放音乐',
        reply: '周杰伦……品味还不赖嘛。歌已经放上了，自己听吧。',
        viewport: viewports.music()
      },
      'browser-weather': {
        prompt: '搜索天气',
        loading: '正在搜索天气信息',
        reply: '查好了，今天多云转晴，22℃。出门别忘带伞……才不是特意提醒你。',
        viewport: viewports.weather()
      },
      'vision-screen': {
        prompt: '看看我的屏幕',
        loading: '正在截取屏幕并分析画面',
        reply: '让我看看……桌面挺整齐的嘛。不过右下角那个窗口，是在摸鱼吧？',
        viewport: viewports.screen()
      },
      'system-notepad': {
        prompt: '打开记事本',
        loading: '正在查找并启动记事本',
        reply: '记事本已经打开了。要写什么？别让我等太久。',
        viewport: viewports.notepad()
      },
      'system-cpu': {
        prompt: '现在 CPU 多少',
        loading: '正在读取系统状态',
        reply: '现在 CPU 占用 32%，很闲。倒是你，别让我一直等着。',
        viewport: viewports.cpu()
      },
      'system-disk': {
        prompt: 'C 盘还剩多少空间',
        loading: '正在读取磁盘信息',
        reply: 'C 盘还剩 86.4 GB，够用。别什么都往桌面堆就行。',
        viewport: viewports.disk()
      },
      'todo-meeting': {
        prompt: '提醒我明天下午三点开会',
        loading: '正在理解你的提醒并加入待办',
        reply: '记下了，明天下午三点开会。到点我会弹通知，不会让你忘的。',
        viewport: viewports.todoMeeting()
      },
      'todo-stove': {
        prompt: '半小时后叫我关火',
        loading: '正在设置半小时后的提醒',
        reply: '半小时后叫你关火，收到。这种事可别忘，很危险的。',
        viewport: viewports.todoStove()
      }
    };

    let runToken = 0;

    function loadingMarkup(command) {
      return `
        <div class="sim-loading">
          <span class="sim-spinner"></span>
          <p>${command.loading}<br><strong>「${command.prompt}」</strong></p>
          <small>模拟演示 · 请稍候</small>
        </div>`;
    }

    function renderViewport(markup, animate = true) {
      viewport.innerHTML = markup;
      if (animate) {
        viewport.classList.remove('is-switching');
        void viewport.offsetWidth;
        viewport.classList.add('is-switching');
      }
    }

    function userMessage(text) {
      const wrap = document.createElement('div');
      wrap.className = 'msg msg-user';
      const p = document.createElement('p');
      const sr = document.createElement('span');
      sr.className = 'sr-only';
      sr.textContent = '你：';
      p.append(sr, document.createTextNode(text));
      wrap.append(p);
      return wrap;
    }

    function typingMessage() {
      const wrap = document.createElement('div');
      wrap.className = 'msg msg-bot is-typing';
      wrap.innerHTML = `
        <span class="avatar-crop avatar-sm" aria-hidden="true"><img src="${avatarImg}" alt="" width="1024" height="1024"></span>
        <p><span class="sr-only">丛雨：</span><span class="typing-dots" aria-hidden="true"><i></i><i></i><i></i></span></p>`;
      return wrap;
    }

    function botMessage() {
      const wrap = document.createElement('div');
      wrap.className = 'msg msg-bot';
      wrap.innerHTML = `
        <span class="avatar-crop avatar-sm" aria-hidden="true"><img src="${avatarImg}" alt="" width="1024" height="1024"></span>
        <p><span class="sr-only">丛雨：</span><span class="bot-text"></span></p>`;
      return { wrap, textEl: $('.bot-text', wrap) };
    }

    function setBusy(busy, command) {
      if (chatStatus) chatStatus.classList.toggle('is-busy', busy);
      statusText.textContent = busy ? '正在帮你处理…' : '在线 · 随时待命';
      viewport.setAttribute('aria-busy', String(busy));
      chatLog.setAttribute('aria-busy', String(busy));
      if (busy && command) viewport.setAttribute('aria-label', `正在演示：${command.prompt}`);
    }

    function setActiveButton(id) {
      commandButtons.forEach((button) => {
        button.classList.toggle('is-active', button.dataset.command === id);
      });
    }

    // 手机端：点选指令后，把指令条与整个模拟桌面一起带入视口
    function bringStageIntoView() {
      if (!commandPanel || window.innerWidth > 760) return;
      const top = commandPanel.getBoundingClientRect().top;
      if (Math.abs(top - 72) <= 8) return;
      const target = window.scrollY + top - 72;
      window.scrollTo({
        top: Math.max(0, target),
        behavior: REDUCED_MOTION ? 'auto' : 'smooth'
      });
    }

    async function runCommand(id) {
      const command = commands[id];
      if (!command) return;

      const token = ++runToken;
      setActiveButton(id);
      bringStageIntoView();
      setBusy(true, command);
      chatLog.innerHTML = '';
      chatLog.appendChild(userMessage(command.prompt));
      chatLog.scrollTop = chatLog.scrollHeight;

      renderViewport(loadingMarkup(command));

      await wait(REDUCED_MOTION ? 80 : 420);
      if (token !== runToken) return;

      chatLog.appendChild(typingMessage());
      chatLog.scrollTop = chatLog.scrollHeight;

      await wait(REDUCED_MOTION ? 120 : 640);
      if (token !== runToken) return;

      renderViewport(command.viewport);
      const typing = $('.msg-bot.is-typing', chatLog);
      if (typing) typing.remove();

      const bot = botMessage();
      chatLog.appendChild(bot.wrap);
      chatLog.scrollTop = chatLog.scrollHeight;

      if (REDUCED_MOTION) {
        bot.textEl.textContent = command.reply;
      } else {
        for (let i = 1; i <= command.reply.length; i += 1) {
          if (token !== runToken) return;
          bot.textEl.textContent = command.reply.slice(0, i);
          if (i % 3 === 0) chatLog.scrollTop = chatLog.scrollHeight;
          await wait(26);
        }
      }

      if (token !== runToken) return;
      chatLog.scrollTop = chatLog.scrollHeight;
      setBusy(false);
    }

    // 首屏静态对话对应第一个指令
    renderViewport(commands['browser-yuzu'].viewport, false);
    viewport.setAttribute('aria-label', '模拟演示画面：柚子社官网');

    commandButtons.forEach((button) => {
      button.addEventListener('click', () => runCommand(button.dataset.command));
    });
  }

  /* ---------------------------------------------------------
     4. 换装与表情预览
     --------------------------------------------------------- */
  function initStudio() {
    const stage = $('#studio-stage');
    const stageChar = $('#stage-char');
    const layers = [$('#stage-layer-a'), $('#stage-layer-b')];
    const outfitLabel = $('#stage-outfit-label');
    const expressionLabel = $('#stage-expression-label');
    const outfitDesc = $('#outfit-desc');
    const resetBtn = $('#reset-expression');
    const outfitButtons = $$('.outfit-btn');
    const expressionButtons = $$('.expr-btn');

    if (!stage || !stageChar || !layers[0] || !layers[1]) return;

    const outfits = {
      shendao: {
        name: '神道服',
        desc: '蝴蝶结与神道装束，是她最常穿的招牌模样。蝴蝶结一甩，就知道她要开始指挥你了。'
      },
      uniform: {
        name: '学生制服',
        desc: '蓝白水手服配红色领结，干净又精神。看起来像刚放学，其实随时准备帮你打开浏览器。'
      },
      yukata: {
        name: '浴衣',
        desc: '淡紫花纹浴衣，适合夏夜、烟花和一杯冰汽水。就算穿得休闲，吐槽你的准头也不会变。'
      },
      casual: {
        name: '常服',
        desc: '粉色上衣与暖黄腰带，日常出门刚刚好。周末不想被打扰的时候，就让她穿这套陪你发呆。'
      }
    };

    const expressions = {
      normal: { name: '平静', file: 'normal' },
      happy: { name: '开心', file: 'happy' },
      angry: { name: '生气', file: 'angry' },
      shy: { name: '害羞', file: 'shy' },
      surprise: { name: '惊讶', file: 'surprise' },
      dislike: { name: '嫌弃', file: 'dislike' }
    };

    const srcFor = (outfit, expression) =>
      `assets/images/characters/${outfit}/${expressions[expression].file}.png`;
    const altFor = (outfit, expression) =>
      `丛雨，${outfits[outfit].name}，${expressions[expression].name}表情`;

    // 预加载全部 20 张组合图
    Object.keys(outfits).forEach((outfit) => {
      Object.keys(expressions).forEach((expression) => {
        const img = new Image();
        img.src = srcFor(outfit, expression);
      });
    });

    let currentOutfit = 'shendao';
    let currentExpression = 'normal';
    let activeLayer = 0;
    let swapToken = 0;

    function swapImage(src, alt, bounce) {
      const token = ++swapToken;
      const nextIndex = 1 - activeLayer;
      const next = layers[nextIndex];
      const prev = layers[activeLayer];
      let finished = false;

      const finish = () => {
        if (finished || token !== swapToken) return;
        finished = true;
        next.onload = null;
        next.onerror = null;

        next.alt = alt;
        next.removeAttribute('aria-hidden');
        next.classList.add('is-active');
        prev.classList.remove('is-active');
        prev.setAttribute('aria-hidden', 'true');
        activeLayer = nextIndex;

        if (bounce) {
          stageChar.classList.remove('is-bouncing');
          void stageChar.offsetWidth;
          stageChar.classList.add('is-bouncing');
        }
      };

      next.onload = finish;
      next.onerror = finish;
      next.src = src;
      if (next.complete) finish();
    }

    function applyStudio(bounce = true) {
      const outfit = outfits[currentOutfit];
      const expression = expressions[currentExpression];

      stage.dataset.outfit = currentOutfit;
      stage.dataset.expression = currentExpression;
      outfitLabel.textContent = outfit.name;
      expressionLabel.textContent = `表情 · ${expression.name}`;
      outfitDesc.textContent = outfit.desc;

      outfitButtons.forEach((button) => {
        button.setAttribute('aria-pressed', String(button.dataset.outfit === currentOutfit));
      });
      expressionButtons.forEach((button) => {
        button.setAttribute('aria-pressed', String(button.dataset.expression === currentExpression));
      });
      if (resetBtn) resetBtn.disabled = currentExpression === 'normal';

      swapImage(srcFor(currentOutfit, currentExpression), altFor(currentOutfit, currentExpression), bounce);
    }

    outfitButtons.forEach((button) => {
      button.addEventListener('click', () => {
        const next = button.dataset.outfit;
        if (!next || next === currentOutfit || !outfits[next]) return;
        currentOutfit = next;
        applyStudio(true);
      });
    });

    expressionButtons.forEach((button) => {
      button.addEventListener('click', () => {
        const next = button.dataset.expression;
        if (!next || next === currentExpression || !expressions[next]) return;
        currentExpression = next;
        applyStudio(true);
      });
    });

    if (resetBtn) {
      resetBtn.addEventListener('click', () => {
        if (currentExpression === 'normal') return;
        currentExpression = 'normal';
        applyStudio(true);
      });
    }

    stageChar.addEventListener('animationend', () => {
      stageChar.classList.remove('is-bouncing');
    });

    applyStudio(false);
  }

  /* ---------------------------------------------------------
     5. 复制校验码与命令
     --------------------------------------------------------- */
  function initCopy() {
    const toast = $('#toast');
    let toastTimer = null;

    function showToast(message) {
      if (!toast) return;
      toast.textContent = message;
      toast.classList.add('is-visible');
      window.clearTimeout(toastTimer);
      toastTimer = window.setTimeout(() => toast.classList.remove('is-visible'), 2200);
    }

    async function copyText(text) {
      try {
        if (navigator.clipboard && window.isSecureContext) {
          await navigator.clipboard.writeText(text);
          return true;
        }
      } catch (_error) {
        // 继续走降级方案
      }

      try {
        const area = document.createElement('textarea');
        area.value = text;
        area.setAttribute('readonly', '');
        area.style.position = 'fixed';
        area.style.top = '-9999px';
        area.style.left = '-9999px';
        document.body.appendChild(area);
        area.select();
        area.setSelectionRange(0, area.value.length);
        const ok = document.execCommand('copy');
        area.remove();
        return ok;
      } catch (_error) {
        return false;
      }
    }

    function flashButton(button, success, originalText, successText) {
      if (!button) return;
      button.classList.toggle('is-copied', success);
      if (successText) button.textContent = success ? successText : originalText;
      window.clearTimeout(button._copyTimer);
      button._copyTimer = window.setTimeout(() => {
        button.classList.remove('is-copied');
        if (successText) button.textContent = originalText;
      }, 1900);
    }

    $$('[data-copy-value]').forEach((button) => {
      button.addEventListener('click', async () => {
        const label = $('.copy-label', button);
        const original = label ? label.textContent : '';
        const ok = await copyText(button.dataset.copyValue || '');
        if (label) {
          label.textContent = ok ? '已复制' : '复制失败';
          window.clearTimeout(button._copyTimer);
          button._copyTimer = window.setTimeout(() => {
            label.textContent = original;
            button.classList.remove('is-copied');
          }, 1900);
        }
        button.classList.toggle('is-copied', ok);
        showToast(ok ? 'SHA-256 校验码已复制，下载后记得核对' : '复制失败，请手动选择校验码复制');
      });
    });

    $$('.code-copy[data-copy-target]').forEach((button) => {
      button.addEventListener('click', async () => {
        const target = document.getElementById(button.dataset.copyTarget);
        if (!target) return;
        const original = button.textContent;
        const ok = await copyText(target.textContent);
        flashButton(button, ok, original, ok ? '已复制' : '复制失败');
        showToast(ok ? '命令已复制到剪贴板' : '复制失败，请手动选择命令复制');
      });
    });
  }

  /* ---------------------------------------------------------
     6. FAQ 手风琴：一次只展开一个
     --------------------------------------------------------- */
  function initFaq() {
    const items = $$('.faq-item');
    items.forEach((item) => {
      item.addEventListener('toggle', () => {
        if (!item.open) return;
        items.forEach((other) => {
          if (other !== item && other.open) other.open = false;
        });
      });
    });
  }

  /* ---------------------------------------------------------
     7. 滚动显现
     --------------------------------------------------------- */
  function initReveal() {
    if (REDUCED_MOTION || !('IntersectionObserver' in window)) return;

    const targets = $$('.reveal');
    const observer = new IntersectionObserver(
      (entries) => {
        entries.forEach((entry) => {
          if (!entry.isIntersecting) return;
          entry.target.classList.add('is-visible');
          observer.unobserve(entry.target);
        });
      },
      { threshold: 0.08, rootMargin: '0px 0px -36px 0px' }
    );

    targets.forEach((element) => {
      const rect = element.getBoundingClientRect();
      // 只隐藏首屏之外、尚未进入视口的元素，避免首屏闪烁
      if (rect.top > window.innerHeight * 0.94) {
        element.classList.add('will-reveal');
        observer.observe(element);
      }
    });
  }

  initNavigation();
  initHeroAnimation();
  initDemo();
  initStudio();
  initCopy();
  initFaq();
  initReveal();
})();
