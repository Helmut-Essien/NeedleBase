(() => {
  const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  // Mobile landing drawer. Without JS the toggle is href="#lp-drawer" and CSS :target opens it.
  // With JS: dialog semantics, inert outside, focus trap, Escape / backdrop / close / link.
  const menu = document.querySelector('[data-lp-menu]');
  const drawer = document.getElementById('lp-drawer');
  const backdrop = document.getElementById('lp-drawer-backdrop');
  if (menu && drawer) {
    const body = document.body;
    const outside = document.querySelectorAll('[data-lp-drawer-outside]');
    let scrollY = 0;
    const mobileNav = window.matchMedia('(max-width: 899.98px)');
    const focusables = () =>
      [...drawer.querySelectorAll('a[href], button:not([disabled]), [tabindex]:not([tabindex="-1"])')]
        .filter((el) => el.getClientRects().length > 0 && !el.hasAttribute('disabled'));
    const isOpen = () => body.classList.contains('lp-nav-open');
    const setInert = (on) => {
      outside.forEach((el) => {
        if (on) el.setAttribute('inert', '');
        else el.removeAttribute('inert');
      });
    };
    const clearHash = () => {
      if (location.hash === '#lp-drawer') {
        history.replaceState(history.state, '', location.pathname + location.search);
      }
    };
    const open = () => {
      if (isOpen() || !mobileNav.matches) return;
      clearHash();
      scrollY = window.scrollY;
      body.style.position = 'fixed';
      body.style.top = `-${scrollY}px`;
      body.style.width = '100%';
      drawer.hidden = false;
      if (backdrop) backdrop.hidden = false;
      body.classList.add('lp-nav-open');
      drawer.classList.add('is-open');
      backdrop?.classList.add('is-open');
      menu.setAttribute('aria-expanded', 'true');
      menu.setAttribute('aria-label', 'Close menu');
      drawer.setAttribute('role', 'dialog');
      drawer.setAttribute('aria-modal', 'true');
      if (!drawer.hasAttribute('tabindex')) drawer.setAttribute('tabindex', '-1');
      setInert(true);
      const list = focusables();
      requestAnimationFrame(() => (list[0] || drawer).focus({ preventScroll: true }));
    };
    const close = (restore) => {
      if (!isOpen()) return;
      body.classList.remove('lp-nav-open');
      drawer.classList.remove('is-open');
      backdrop?.classList.remove('is-open');
      body.style.position = '';
      body.style.top = '';
      body.style.width = '';
      window.scrollTo(0, scrollY);
      menu.setAttribute('aria-expanded', 'false');
      menu.setAttribute('aria-label', 'Open menu');
      drawer.removeAttribute('role');
      drawer.removeAttribute('aria-modal');
      setInert(false);
      const hide = () => {
        drawer.hidden = true;
        if (backdrop) backdrop.hidden = true;
        drawer.removeEventListener('transitionend', hide);
      };
      if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) hide();
      else {
        drawer.addEventListener('transitionend', hide, { once: true });
        setTimeout(hide, 320);
      }
      clearHash();
      if (restore !== false) menu.focus({ preventScroll: true });
    };

    menu.addEventListener('click', (e) => {
      e.preventDefault();
      if (isOpen()) close();
      else open();
    });
    // Space activates role=button links (no-JS fallback uses <a>)
    document.addEventListener('keydown', (e) => {
      const t = e.target;
      if ((e.key === ' ' || e.key === 'Spacebar') && t.getAttribute && t.getAttribute('role') === 'button' && t.tagName === 'A' && (t === menu || drawer.contains(t))) {
        e.preventDefault();
        t.click();
      }
    });
    backdrop?.addEventListener('click', (e) => {
      e.preventDefault();
      close();
    });
    drawer.querySelectorAll('[data-lp-close]').forEach((el) => {
      el.addEventListener('click', (e) => {
        if (el.getAttribute('href') === '#' || el.classList.contains('lp-drawer__close')) e.preventDefault();
        close(el.classList.contains('lp-drawer__close') ? true : false);
      });
    });

    document.addEventListener('keydown', (e) => {
      if (!isOpen()) return;
      if (e.key === 'Escape') {
        e.preventDefault();
        close();
        return;
      }
      if (e.key !== 'Tab') return;
      const list = focusables();
      if (list.length < 2) {
        e.preventDefault();
        (list[0] || drawer).focus();
        return;
      }
      const first = list[0];
      const last = list[list.length - 1];
      if (!drawer.contains(document.activeElement)) {
        e.preventDefault();
        first.focus();
      } else if (e.shiftKey && document.activeElement === first) {
        e.preventDefault();
        last.focus();
      } else if (!e.shiftKey && document.activeElement === last) {
        e.preventDefault();
        first.focus();
      }
    });

    const onMq = () => { if (!mobileNav.matches) close(false); };
    if (mobileNav.addEventListener) mobileNav.addEventListener('change', onMq);
    else mobileNav.addListener(onMq);
    if (location.hash === '#lp-drawer' && mobileNav.matches) open();
    window.addEventListener('pageshow', (e) => { if (e.persisted) close(false); });
    window.addEventListener('pagehide', () => close(false));
  }

  // Highlight the nav link for the section currently in view
  const sectionLinks = [...document.querySelectorAll('[data-lp-nav-link]')];
  if (sectionLinks.length && 'IntersectionObserver' in window) {
    const linkById = new Map();
    sectionLinks.forEach((a) => {
      const id = (a.getAttribute('href') || '').replace(/^#/, '');
      if (id) {
        if (!linkById.has(id)) linkById.set(id, []);
        linkById.get(id).push(a);
      }
    });
    const sections = [...linkById.keys()]
      .map((id) => document.getElementById(id))
      .filter(Boolean);
    const setActive = (id) => {
      sectionLinks.forEach((a) => {
        const on = (a.getAttribute('href') || '') === '#' + id;
        a.classList.toggle('is-active', on);
        if (on) a.setAttribute('aria-current', 'location');
        else a.removeAttribute('aria-current');
      });
    };
    if (sections.length) {
      const pick = () => {
        const marker = Math.max(72, (document.querySelector('.lp-nav')?.getBoundingClientRect().bottom || 64) + 8);
        let best = '';
        // Last section whose top has reached / passed the marker (classic scroll-spy).
        // While the hero is still in view and no section has reached the marker, clear current.
        sections.forEach((s) => {
          if (s.getBoundingClientRect().top <= marker + 12) best = s.id;
        });
        setActive(best);
      };
      pick();
      window.addEventListener('scroll', pick, { passive: true });
      window.addEventListener('resize', pick);
    }
  }

  const nav = document.querySelector('.lp-nav');
  if (nav) {
    const onScroll = () => nav.classList.toggle('is-scrolled', window.scrollY > 8);
    onScroll();
    window.addEventListener('scroll', onScroll, { passive: true });
  }

  // Header "Get started": outline while hero CTA is on screen; filled after it scrolls away.
  // Without IntersectionObserver / JS, it stays the outline (ghost) style from CSS.
  const heroCta = document.querySelector('[data-lp-hero-cta]');
  const navCtas = [...document.querySelectorAll('[data-lp-nav-cta]')];
  const setNavCtaSolid = (solid) => {
    navCtas.forEach((el) => el.classList.toggle('is-solid', solid));
    document.documentElement.classList.toggle('lp-nav-cta-solid', solid);
  };
  if (heroCta && navCtas.length) {
    if ('IntersectionObserver' in window) {
      const ioNav = new IntersectionObserver((entries) => {
        const e = entries[0];
        setNavCtaSolid(!(e && e.isIntersecting));
      }, { threshold: 0, rootMargin: '-64px 0px 0px 0px' });
      ioNav.observe(heroCta);
    } else {
      setNavCtaSolid(false);
    }
  }

  // Progressive reveal: hide below-fold blocks, float in on scroll. Hero has no data-lp-reveal.
  const revealables = [...document.querySelectorAll('[data-lp-reveal]')];
  const revealAll = () => {
    revealables.forEach((el) => el.classList.add('is-in'));
    document.documentElement.classList.remove('lp-reveal-ready');
  };

  const bootReveal = () => {
    if (reduce || !('IntersectionObserver' in window) || revealables.length === 0) {
      revealAll();
      return;
    }

    const vh = window.innerHeight || document.documentElement.clientHeight;
    // Only pre-show what is already on screen — leave everything below the fold hidden.
    // display:none / zero-size blocks (e.g. .lp-glance on desktop) get is-in so they
    // are not stuck at opacity:0 if a media query later shows them.
    revealables.forEach((el) => {
      const r = el.getBoundingClientRect();
      const hiddenLayout = r.height < 1 || r.width < 1;
      if (hiddenLayout || (r.top < vh * 0.92 && r.bottom > 24)) el.classList.add('is-in');
    });

    document.documentElement.classList.add('lp-reveal-ready');

    const io = new IntersectionObserver((entries) => {
      for (const e of entries) {
        if (e.isIntersecting || e.intersectionRatio > 0) {
          e.target.classList.add('is-in');
          io.unobserve(e.target);
        }
      }
    }, { threshold: [0, 0.06, 0.12], rootMargin: '0px 0px -4% 0px' });

    revealables.forEach((el) => {
      if (!el.classList.contains('is-in')) io.observe(el);
    });

    // Bottom of page: rootMargin can leave the last block shy of intersecting.
    const revealNearBottom = () => {
      const doc = document.documentElement;
      const nearEnd = window.scrollY + vh >= doc.scrollHeight - 48;
      if (!nearEnd) return;
      revealables.forEach((el) => {
        if (el.classList.contains('is-in')) return;
        const r = el.getBoundingClientRect();
        if (r.top < vh + 80) {
          el.classList.add('is-in');
          io.unobserve(el);
        }
      });
    };
    window.addEventListener('scroll', revealNearBottom, { passive: true });
    revealNearBottom();

    // Keyboard / assistive: show a block if focus lands inside it before scroll.
    document.addEventListener('focusin', (ev) => {
      const host = ev.target && ev.target.closest && ev.target.closest('[data-lp-reveal]');
      if (host && !host.classList.contains('is-in')) {
        host.classList.add('is-in');
        io.unobserve(host);
      }
    });

    // Last-resort safety only (broken IO / very odd viewports) — not a short force-show.
    window.setTimeout(() => {
      revealables.forEach((el) => {
        if (!el.classList.contains('is-in')) el.classList.add('is-in');
      });
    }, 20000);

    window.addEventListener('beforeprint', revealAll);
  };

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', bootReveal, { once: true });
  } else {
    bootReveal();
  }

  let motionOn = false;
  const enableMotion = () => {
    if (motionOn || reduce) return;
    motionOn = true;
    document.documentElement.classList.add('lp-motion-on');

    document.querySelectorAll('[data-lp-tilt]').forEach((el) => {
      el.addEventListener('pointermove', (e) => {
        const r = el.getBoundingClientRect();
        const x = (e.clientX - r.left) / r.width - 0.5;
        const y = (e.clientY - r.top) / r.height - 0.5;
        el.style.transform = `perspective(800px) rotateX(${(-y * 5).toFixed(2)}deg) rotateY(${(x * 7).toFixed(2)}deg) translateY(-2px)`;
      });
      el.addEventListener('pointerleave', () => { el.style.transform = ''; });
    });
  };

  if (!reduce && !window.matchMedia('(update: slow)').matches) {
    // Ambient loops (device float, etc.) without waiting for a click — still idle-friendly.
    window.setTimeout(enableMotion, 700);
    const once = () => {
      enableMotion();
      window.removeEventListener('pointerdown', once);
      window.removeEventListener('touchstart', once);
      window.removeEventListener('keydown', once);
      window.removeEventListener('scroll', once);
    };
    window.addEventListener('pointerdown', once, { passive: true });
    window.addEventListener('touchstart', once, { passive: true });
    window.addEventListener('keydown', once);
    window.addEventListener('scroll', once, { passive: true });
  }

  // Gentle hero parallax (off under reduced motion / low-power via `reduce`).
  const heroMedia = document.querySelector('[data-lp-parallax-y]');
  const mqDesktop = window.matchMedia('(min-width: 900px)');
  if (heroMedia && !reduce && !window.matchMedia('(update: slow)').matches && mqDesktop.matches) {
    let ticking = false;
    const apply = () => {
      ticking = false;
      const y = window.scrollY;
      if (y > 1200) return;
      heroMedia.style.transform = 'translate3d(0, ' + (y * 0.18).toFixed(1) + 'px, 0) scale(1.06)';
    };
    window.addEventListener('scroll', () => {
      if (!ticking) {
        ticking = true;
        requestAnimationFrame(apply);
      }
    }, { passive: true });
  }




  // Mobile sticky download bar: show after the hero leaves, hide near the closing CTA.
  const stickyBar = document.querySelector('[data-lp-sticky-download]');
  const heroSection = document.querySelector('#top');
  const closeSection = document.querySelector('#contact') || document.querySelector('.lp-footer');
  if (stickyBar && heroSection && 'IntersectionObserver' in window) {
    const mqSticky = window.matchMedia('(max-width: 899px)');
    const isVisible = (el, pad) => {
      if (!el) return false;
      const r = el.getBoundingClientRect();
      return r.bottom > pad && r.top < (window.innerHeight - pad);
    };
    const syncSticky = () => {
      const heroInView = isVisible(heroSection, 32);
      const closeInView = isVisible(closeSection, 48);
      const show = mqSticky.matches && !heroInView && !closeInView;
      stickyBar.classList.toggle('is-visible', show);
      stickyBar.setAttribute('aria-hidden', show ? 'false' : 'true');
      if (show) stickyBar.removeAttribute('inert');
      else stickyBar.setAttribute('inert', '');
    };
    const io = new IntersectionObserver(() => { syncSticky(); }, { threshold: 0, rootMargin: '80px 0px 0px 0px' });
    io.observe(heroSection);
    if (closeSection) io.observe(closeSection);
    window.addEventListener('scroll', syncSticky, { passive: true });
    window.addEventListener('resize', syncSticky);
    if (typeof mqSticky.addEventListener === 'function') mqSticky.addEventListener('change', syncSticky);
    syncSticky();
  }

})();
