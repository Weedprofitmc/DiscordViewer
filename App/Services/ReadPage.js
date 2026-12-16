// Connector for the two third-party pages only. Never run on a sign-in page.
// The native host independently checks the URL before and after each read.
(expectedOrigin, service) => {
  if (location.origin !== expectedOrigin || window !== top) return {state: "ignore"};
  const tracker = service === "Tracker";
  const home = location.pathname === "/";
  const profile = tracker
    ? /^\/(?:profile|tracker\/user)\/\d{15,20}\/?$/.test(location.pathname)
    : /^\/members\/\d{15,20}\/?$/.test(location.pathname);
  const alias = /^\/[a-zA-Z0-9._-]{2,64}\/?$/.test(location.pathname) &&
    !/^\/(?:auth|api|servers|functions|gallery|events|news|settings|tos|privacy|links|advertising|faq|feed|tracking|features|legal|login|logout)\/?$/.test(location.pathname);
  if (!home && !profile && !alias) return {state: "ignore"};
  if (!document.body || document.readyState === "loading") return {state: "starting"};
  const visible = el => {
    if (!el || el.getClientRects().length === 0) return false;
    for (let it = el; it; it = it.parentElement) {
      const css = getComputedStyle(it);
      if (it.getAttribute("aria-hidden") === "true" || css.visibility === "hidden" || css.display === "none" || +css.opacity < .1 ||
          /blur\([1-9]/.test(css.filter)) return false;
    }
    return true;
  };
  const page = document.body.innerText;
  if (/Just a moment|Один момент|Checking your browser|Проверка безопасности|Выполнение проверки|Verify you are human|Подтвердите, что вы человек/i.test(document.title + "\n" + page.slice(0,600)))
    return {state:"verify"};
  if (/^(?:Too many requests|Слишком много запросов|Превышен лимит запросов)/im.test(page))
    return {state:"limit"};
  if (tracker && visible(document.getElementById("beta-notice-title"))) {
    const title = document.getElementById("beta-notice-title");
    const box = title.closest('[role="dialog"]') || title.parentElement?.parentElement;
    const close = box?.querySelector('button[aria-label="Закрыть"]');
    if (visible(close) && title.innerText.trim() === "Сайт в бета-тестировании") {
      close.click(); // Only dismiss the informational beta announcement.
      return {state:"beta"};
    }
    return {state:"notice"};
  }
  const loginText = /Войдите в свой аккаунт|Чтобы просматривать профили, войдите|Войдите, чтобы просматривать профили|Авторизация нужна для защиты данных|Sign in to (?:view|see) profiles|Log in to your account/i;
  const loginVisible = Array.from(document.querySelectorAll('h1,h2,h3,h4,h5,h6,aside,p,span,div'))
    .some(el => el.textContent.length < 500 && loginText.test(el.textContent) &&
      !Array.from(el.children).some(child => loginText.test(child.textContent)) && visible(el));
  if (loginVisible ||
      visible(document.getElementById("auth-required-title"))) return {state:"login"};
  if (/^(?:Пользователь не найден|Такой пользователь не найден|Профиль не найден|Ничего не найдено|Не найдено совпадений|User not found|No results found)[.! ]*$/im.test(page))
    return {state:"missing"};
  if (home) {
    const search = tracker ? 'form input[aria-label="Никнейм или ID"]' : 'form input[type=search][name=searchValue]';
    const input = Array.from(document.querySelectorAll(search)).find(visible);
    const matches = Array.from(document.querySelectorAll('form [role="option"], [role="listbox"] a')).filter(visible);
    if (matches.length > 1) return {state:"choice"};
    return {state: input && document.readyState === "complete" ? "search" : input ? "hydrate" : document.querySelector(search) ? "invisible" : "noInput"};
  }
  // No content is returned when the page presents an access gate or is obscured.
  const main = Array.from(document.querySelectorAll('main,[role="main"]')).reverse()
    .find(el => visible(el) && el.getAttribute("aria-busy") !== "true");
  if (!visible(main)) return {state:"noMain"};
  if (Array.from(document.querySelectorAll('[aria-modal=true],dialog[open],.modal.show')).some(visible))
    return {state:"notice"};
  const labels = /^(?:discord\s*id|username|имя пользователя|тег|регистрация|дата регистрации|создал аккаунт|аккаунт создан|просмотров|просмотры|репутация|всего в войсе|сообщений|голосовая активность|на серверах|серверов|подписчиков|подписок|первое появление|статус пользователя|статус|status|последний заход|последний онлайн|последнее появление|last seen)(?:\s*:|\s*$|\s+\d)/i;
  const rows = [];
  const nodes = main.querySelectorAll('div,span,strong,p,dt,th,td,b,li,h1,h2,h3,h4,label');
  let relevant = false;
  for (const n of nodes) {
    if (n.childElementCount > 6) continue;
    const line = n.innerText?.trim() || "";
    if (!line || line.length > 150 || !labels.test(line) || !visible(n)) continue;
    if (n.closest('form,nav,footer,[role="dialog"],[aria-hidden="true"]')) continue;
    if (n.closest('[class*="comment" i],[class*="chatBox" i],[class*="chat-box" i]')) continue;
    let text = line;
    if (!line.replace(labels,"").trim()) {
      let next = n.nextElementSibling;
      if (!next && n.parentElement?.innerText.trim() === line) next = n.parentElement.nextElementSibling;
      if (next && visible(next)) {
        const value = next.innerText?.trim() || "";
        if (value && value.length < 90 && !labels.test(value)) text += "\n" + value;
      }
    }
    if (!rows.includes(text)) rows.push(text);
    if (/^(?:discord\s*id|username|создал аккаунт|регистрация|аккаунт создан)/i.test(text)) relevant = true;
    if (rows.length >= 30) break;
  }
  if (!relevant) return {state:"loading"};
  let heading = "";
  for (const h of main.querySelectorAll("h1,h2")) {
    if (visible(h) && /^@?[a-zA-Z0-9._]{2,32}$/.test(h.innerText.trim())) {
      heading = h.innerText.trim();
      break;
    }
  }
  const profileId = location.pathname.match(/\d{15,20}/)?.[0] ||
    rows.filter(row=>/^discord\s*id/i.test(row)).map(row=>row.match(/\d{15,20}/)?.[0]).find(Boolean);
  const images=Array.from(main.querySelectorAll('img')).filter(visible)
    .filter(el=>!el.closest('[class*="history" i],[class*="comment" i],nav,[role="dialog"]'));
  const assetUrl = value => {
    try {
      let u=new URL(value,location.origin);
      if(u.pathname==="/_next/image" && u.searchParams.get("url"))u=new URL(u.searchParams.get("url"),location.origin);
      return u.protocol==="https:"?u.href:null;
    }catch{return null;}
  };
  const findImage = kind => {
    const urls=images.map(el=>assetUrl(el.currentSrc||el.src)).filter(Boolean)
      .filter(url=>url.includes('/'+kind+'/'+profileId+'/'));
    if(kind==="banners")
      for(const el of main.querySelectorAll('[class*="banner" i],[data-testid*="banner" i]'))
        if(visible(el)) {
          const match=getComputedStyle(el).backgroundImage.match(/url\(["']?(.*?)["']?\)/);
          const url=match&&assetUrl(match[1]);
          if(url?.includes('/banners/'+profileId+'/'))urls.push(url);
        }
    if(kind==="avatars" && !urls.length)
      for(const img of images)
        if(/^(?:User Avatar|Аватар пользователя)$/i.test(img.alt.trim())) {
          const url=assetUrl(img.currentSrc||img.src);
          if(url)urls.push(url);
        }
    const unique=Array.from(new Set(urls));
    return unique.length===1?unique[0]:null;
  };
  let acquaintances=null;
  const acquaintanceTitle=Array.from(main.querySelectorAll('h2,h3,h4,h5'))
    .find(el=>visible(el)&&/^(?:Знакомые|Возможные друзья|Частые собеседники|Acquaintances)(?:\s*\(\d+\))?$/i.test(el.innerText.trim()));
  if(acquaintanceTitle) {
    const section=acquaintanceTitle.closest('section')||acquaintanceTitle.parentElement;
    acquaintances=Array.from(section.querySelectorAll('a[href]')).filter(visible)
      .map(el=>el.getAttribute('href')?.match(/\/(?:members|profile|tracker\/user)\/(\d{15,20})/)?.[1])
      .filter(id=>id&&id!==profileId).slice(0,100);
    if(!acquaintances.length)acquaintances=null;
  }
  const display=Array.from(main.querySelectorAll('h1,h2')).find(el=>visible(el)&&el.innerText.trim().length<=72);
  const bio=Array.from(main.querySelectorAll('[data-profile-bio],[class*="user-bio"],[class*="profile-bio"],[data-testid="user-bio"]')).find(visible);
  const removed=Array.from(main.querySelectorAll('[data-profile-empty]')).filter(visible)
    .map(el=>el.getAttribute('data-profile-empty')).filter(name=>["Аватар","Баннер","О себе"].includes(name));
  return {state:"profile", rows:rows, heading:heading, avatar:findImage("avatars"),banner:findImage("banners"),
    displayName:display?.innerText.trim()||null,about:bio?.innerText.trim()||null,acquaintances,
    relationLabel:acquaintanceTitle?.innerText.trim()||null,relationsComplete:false,removed};
}
