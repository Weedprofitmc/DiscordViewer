// Submit through the site's own search form. Values are JSON encoded by the host.
(origin, service, handle) => {
  if (location.origin !== origin || location.pathname !== "/" || window !== top ||
      !/^[a-z0-9._]{2,32}$/.test(handle)) return false;
  const selector = service === "Tracker"
    ? 'form input[aria-label="Никнейм или ID"]'
    : 'form input[type="search"][name="searchValue"]';
  const input = Array.from(document.querySelectorAll(selector)).find(e => e.getBoundingClientRect().width > 20);
  if (!input || input.disabled || !input.form) return false;
  const button = input.form.querySelector('button[type="submit"]');
  if (!button) return false;
  const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,"value").set;
  setter.call(input,handle);
  input.dispatchEvent(new Event("input",{bubbles:true}));
  input.dispatchEvent(new Event("change",{bubbles:true}));
  if (input.value !== handle) return false;
  // React commits the input state before the next task. Avoid synthetic key sequences.
  setTimeout(() => {
    if (location.origin === origin && location.pathname === "/" && input.isConnected &&
        input.value === handle && !button.disabled) button.click();
  }, 70);
  return true;
}
