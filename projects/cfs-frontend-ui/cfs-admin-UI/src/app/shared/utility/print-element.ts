/** Prints one element with its own styles, through a hidden frame, so the rest of the page never prints. */
export function printElement(el: HTMLElement, title: string, css: string, page: string): void {
  const frame = document.createElement('iframe');
  frame.setAttribute('aria-hidden', 'true');
  frame.style.cssText = 'position:fixed;right:0;bottom:0;width:0;height:0;border:0';
  document.body.appendChild(frame);
  const doc = frame.contentDocument!;
  const safe = title.replace(/[<>&]/g, '');
  doc.open();
  doc.write(`<!doctype html><html><head><meta charset="utf-8"><title>${safe}</title><style>${css}@page{size:${page};margin:8mm}body{margin:0;-webkit-print-color-adjust:exact;print-color-adjust:exact}</style></head><body>${el.outerHTML}</body></html>`);
  doc.close();
  // Let the frame lay out before printing, then tidy up.
  setTimeout(() => {
    frame.contentWindow?.focus();
    frame.contentWindow?.print();
    setTimeout(() => frame.remove(), 1000);
  }, 150);
}
