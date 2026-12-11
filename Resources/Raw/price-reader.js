// Reads listing titles, prices, and links from a marketplace search page.
// The app sets window.__vfConfig to { card, price, title, cardText } before running this; any may be empty.
// cardText is text a card must contain, such as "SOLD", to tell real results from suggested ones.
(() => {
  const config = window.__vfConfig || {};
  const priceRe = /^(?:US\s*)?\$\s?(\d{1,3}(?:,\d{3})*(?:\.\d{2})?|\d+(?:\.\d{2})?)(?:\s*(?:to|-|–)\s*\$?\s?[\d,.]+)?$/i;
  const skipRe = /shipping|delivery|postage|\bwas\b|list price|orig|save|\boff\b|\/mo|per month|coupon/i;
  const clean = s => (s || '').replace(/\s+/g, ' ').trim();
  const textOf = el => clean(el.getAttribute('aria-label') || el.getAttribute('title') || el.getAttribute('alt') || el.innerText);
  const tidyTitle = s => clean(s
    .replace(/Opens in a new window or tab/gi, '')
    .replace(/^SOLD\s+/i, '')
    .replace(/\$\s?[\d,]+(\.\d{2})?\s*$/, ''));
  const struck = el => {
    for (let n = el; n && n !== document.body; n = n.parentElement) {
      if (n.tagName === 'S' || n.tagName === 'DEL' || n.tagName === 'STRIKE') return true;
      if (getComputedStyle(n).textDecorationLine.includes('line-through')) return true;
    }
    return false;
  };
  const amount = t => parseFloat(t.replace(/^[^\d]*/, '').replace(/,/g, ''));

  const cards = config.card ? [...document.querySelectorAll(config.card)] : null;
  const findCard = el => {
    if (cards) return cards.find(c => c.contains(el)) || null;
    let n = el.parentElement;
    for (let i = 0; i < 9 && n; i++, n = n.parentElement) {
      if ([...n.querySelectorAll('a[href]')].some(a => textOf(a).length > 15)) return n;
    }
    return null;
  };

  const candidates = config.price
    ? [...document.querySelectorAll(config.price)]
    : [...document.querySelectorAll('span,div,p,strong,b,bdi,ins')];
  const priceNodes = candidates.filter(el => {
    const t = clean(el.innerText);
    return t.length < 40 && priceRe.test(t) && ![...el.children].some(c => priceRe.test(clean(c.innerText)));
  });

  const out = [];
  const seen = new Set();
  for (const el of priceNodes) {
    const t = clean(el.innerText);
    const around = clean(el.parentElement ? el.parentElement.innerText : '').replace(t, '').slice(0, 80);
    if (struck(el) || (!config.price && skipRe.test(around))) continue;
    const card = findCard(el);
    if (!card || seen.has(card)) continue;
    if (config.cardText && !(card.innerText || '').includes(config.cardText)) continue;

    const links = [...(card.matches('a[href]') ? [card] : []), ...card.querySelectorAll('a[href]')].sort((a, b) => textOf(b).length - textOf(a).length);
    const link = links[0];
    if (!link) continue;
    const titleEl = (config.title && card.querySelector(config.title))
      || [...card.querySelectorAll('h1,h2,h3,h4,[role=heading]')].find(h => textOf(h).length > 10);
    const title = tidyTitle(titleEl ? textOf(titleEl) : textOf(link)).slice(0, 200);
    const price = amount(t);
    if (title.length < 8 || /^shop on /i.test(title) || !(price > 0)) continue;

    seen.add(card);
    out.push({ title, price, url: link.href });
  }
  return JSON.stringify(out.slice(0, 40));
})()
