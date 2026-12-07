const sidebar = document.getElementById('sidebar');
const toggleBtn = document.getElementById('toggleSidebar');
const frame = document.querySelector('iframe[name="contents"]');
const links = [...sidebar.querySelectorAll('a[target="contents"]')];
toggleBtn.setAttribute('aria-controls', 'sidebar');
toggleBtn.setAttribute('aria-expanded', 'true');
if (!toggleBtn.hasAttribute('aria-label')) {
    toggleBtn.setAttribute('aria-label', document.documentElement.lang === 'ja' ? '目次を開閉' : 'Toggle contents');
}
toggleBtn.addEventListener('click', () => {
    const closed = sidebar.classList.toggle('closed');
    toggleBtn.setAttribute('aria-expanded', String(!closed));
});
function markCurrent(href) {
    links.forEach(link => {
        if (link.getAttribute('href') === href) link.setAttribute('aria-current', 'page');
        else link.removeAttribute('aria-current');
    });
}
links.forEach(link => link.addEventListener('click', () => markCurrent(link.getAttribute('href'))));
markCurrent('intro.html');
// A browser may restrict access to file: iframes; click tracking still works there.
frame.addEventListener('load', () => {
    try {
        const url = new URL(frame.contentWindow.location.href);
        markCurrent(url.pathname.split('/').pop() + url.hash);
    } catch (_) { /* Keep the last clicked entry. */ }
});
