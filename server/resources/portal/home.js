const reduced = matchMedia('(prefers-reduced-motion: reduce)');
const route = document.querySelector('[data-route]');
const steps = [...route.querySelectorAll('[data-step]')];
const panels = [...route.querySelectorAll('[data-panel]')];
const markers = [...route.querySelectorAll('[data-marker]')];
const line = route.querySelector('[data-line]');
const cargo = route.querySelector('[data-cargo]');
const length = line.getTotalLength();
const positions = [0, route.querySelector('[data-station-path]').getTotalLength() / length, 1];
let active = 0;
let progress = 0;
let animation = 0;
let visible = false;
let detailEffect;
let lightEffect;

function draw(value) {
    progress = value;
    const point = line.getPointAtLength(length * value);
    line.style.strokeDasharray = `${value} 1`;
    cargo.setAttribute('cx', point.x);
    cargo.setAttribute('cy', point.y);
}

function stop() {
    cancelAnimationFrame(animation);
    animation = 0;
    detailEffect?.cancel();
    lightEffect?.cancel();
    draw(positions[active]);
}

function select(index, focus = false, animate = true) {
    const from = progress;
    const to = positions[index];
    active = index;
    cancelAnimationFrame(animation);
    detailEffect?.cancel();
    steps.forEach((step, i) => {
        step.setAttribute('aria-selected', String(i === active));
        step.tabIndex = i === active ? 0 : -1;
        panels[i].hidden = i !== active;
        markers[i].classList.toggle('active', i === active);
    });
    if (focus) steps[index].focus();
    if (!animate || reduced.matches || !visible || document.hidden || from === to) {
        draw(to);
        return;
    }

    detailEffect = panels[index].animate([{opacity: .72}, {opacity: 1}], {duration: 150, easing: 'ease-out'});
    const start = performance.now();
    const tick = time => {
        const ratio = Math.min(1, (time - start) / 460);
        draw(from + (to - from) * (1 - (1 - ratio) ** 3));
        animation = ratio < 1 ? requestAnimationFrame(tick) : 0;
    };
    animation = requestAnimationFrame(tick);
}

steps[0].parentElement.setAttribute('role', 'tablist');
steps.forEach((step, i) => {
    step.setAttribute('role', 'tab');
    step.setAttribute('aria-controls', panels[i].id);
    panels[i].setAttribute('role', 'tabpanel');
    panels[i].setAttribute('aria-labelledby', step.id);
    step.addEventListener('click', event => {
        event.preventDefault();
        select(i);
    });
    step.addEventListener('keydown', event => {
        const keys = {ArrowLeft: (i + 2) % 3, ArrowRight: (i + 1) % 3, Home: 0, End: 2, ' ': i};
        if (!(event.key in keys)) return;
        event.preventDefault();
        select(keys[event.key], true);
    });
});
select(Math.max(0, panels.findIndex(panel => `#${panel.id}` === location.hash)), false, false);
route.setAttribute('data-enhanced', '');

const routeObserver = new IntersectionObserver(([entry]) => {
    visible = entry.isIntersecting;
    if (!visible) stop();
});
routeObserver.observe(route);
const hero = document.querySelector('.hero-art');
let lightPlayed = false;
const heroObserver = new IntersectionObserver(([entry]) => {
    if (!entry.isIntersecting) lightEffect?.cancel();
    else if (!lightPlayed && !reduced.matches && !document.hidden) {
        lightPlayed = true;
        lightEffect = hero.animate([{opacity: .88}, {opacity: 1}], {duration: 760, easing: 'ease-out'});
    }
});
heroObserver.observe(hero);
const lazy = new IntersectionObserver(entries => {
    for (const {target, isIntersecting} of entries) {
        if (!isIntersecting) continue;
        target.src = target.dataset.lazySrc;
        lazy.unobserve(target);
    }
}, {rootMargin: '120px'});
for (const image of document.querySelectorAll('img[data-lazy-src]')) lazy.observe(image);
function onVisibility() {
    if (document.hidden) stop();
}
document.addEventListener('visibilitychange', onVisibility);
reduced.addEventListener('change', stop);
window.addEventListener('pagehide', event => {
    stop();
    if (event.persisted) return;
    routeObserver.disconnect();
    heroObserver.disconnect();
    lazy.disconnect();
    document.removeEventListener('visibilitychange', onVisibility);
    reduced.removeEventListener('change', stop);
});

const dialog = document.querySelector('[data-gallery-dialog]');
const photo = dialog.querySelector('img');
let opener;
for (const link of document.querySelectorAll('[data-gallery]')) {
    link.addEventListener('click', event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey || typeof dialog.showModal !== 'function') return;
        event.preventDefault();
        opener = link;
        photo.src = link.href;
        photo.alt = link.firstElementChild.alt;
        dialog.showModal();
        if (!reduced.matches) dialog.animate([{opacity: .6}, {opacity: 1}], {duration: 170});
    });
}
dialog.addEventListener('close', () => opener?.focus());
