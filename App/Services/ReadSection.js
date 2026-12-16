(origin, base, expectedId, action, section) => {
  if(location.origin!==origin || window!==top ||
      !(location.pathname===base || location.pathname.startsWith(base.replace(/\/$/,"")+"/")))return null;
  const visible=el=>{
    if(!el||!el.getClientRects().length)return false;
    for(let n=el;n;n=n.parentElement){const s=getComputedStyle(n);
      if(s.display==="none"||s.visibility==="hidden"||+s.opacity<.1||n.getAttribute("aria-hidden")==="true"||/blur\([1-9]/.test(s.filter))return false;}
    return true;
  };
  const main=Array.from(document.querySelectorAll("main,[role=main]")).reverse().find(visible);
  if(!main)return null;
  if(Array.from(main.querySelectorAll(".error-text,[role=alert]")).some(el=>visible(el)&&/429|слишком много запросов|лимит запросов/i.test(el.innerText)))return {state:"limit"};
  const gate=Array.from(main.querySelectorAll("h1,h2,h3,h4,h5,p")).find(el=>visible(el)&&
    /Чтобы просматривать.*войдите|Войдите в.*аккаунт|нужна авторизация|Войдите через Discord/i.test(el.innerText));
  if(gate)return {state:"login"};
  if(action==="click"){
    const labels=section==="Знакомые"?["Знакомые","Возможные друзья"]:section==="Аватары"?["Аватары","Аватарки"]:[section];
    const button=Array.from(document.querySelectorAll("button,[role=tab],a"))
      .find(el=>visible(el)&&!el.disabled&&el.getAttribute("aria-disabled")!=="true"&&labels.includes(el.innerText.trim().replace(/\s*\(\d+\)\s*$/,"").replace(/\s+\d+$/,"")));
    if(!button)return {state:"absent"};
    button.click();return {state:"clicked"};
  }
  if(action==="select"){
    const labels=section==="Аватары"?["Аватары","Аватарки"]:[section];
    for(const select of main.querySelectorAll("select")){
      if(!visible(select)||select.disabled)continue;
      const option=Array.from(select.options).find(o=>labels.includes(o.text.trim()));
      if(!option)continue;
      select.value=option.value;select.dispatchEvent(new Event("change",{bubbles:true}));return {state:"clicked"};
    }
    return {state:"absent"};
  }
  if(section==="Знакомые"){
    const title=Array.from(main.querySelectorAll("h2,h3,h4,h5")).find(el=>visible(el)&&/^(?:Знакомые|Возможные друзья)/i.test(el.innerText.trim()));
    const area=Array.from(main.querySelectorAll("[data-friends-list-links],.friends-table-container")).find(visible)||
      (title&&(title.closest("section")||title.parentElement));
    if(!visible(area))return {state:"waiting"};
    const people=Array.from(area.querySelectorAll('a[href]')).filter(visible).map(a=>{
      const match=a.getAttribute("href").match(/\/(?:members|profile|tracker\/user)\/(\d{15,20})/);
      return match&&match[1]!==expectedId?{id:match[1],name:a.innerText.trim().replace(/\s+/g," ").slice(0,72)}:null;
    }).filter(Boolean).slice(0,100);
    const empty=/Знакомые не найдены|Нет знакомых|Список пуст/i.test(area.innerText);
    const more=Array.from(area.querySelectorAll("button")).some(el=>visible(el)&&!el.disabled&&/загрузить|показать ещё|следующ/i.test(el.innerText));
    return {state:people.length||empty?"ready":"waiting",label:title?.innerText.trim()||"Знакомые",people,
      complete:empty&&!more,history:[]};
  }
  if(section==="Никнеймы"){
    const table=Array.from(main.querySelectorAll("table,[class*=nickname-history],[class*=nicknames]")).find(el=>visible(el)&&/никнейм|nickname|история имён/i.test(el.innerText));
    if(!table)return {state:"waiting"};
    const history=Array.from(table.querySelectorAll("tbody tr")).filter(visible).slice(0,50).map(row=>{
      const cells=Array.from(row.querySelectorAll("td")).map(el=>el.innerText.trim()).filter(Boolean);
      return {kind:"Имя",value:cells.slice(0,-1).join(" · ").slice(0,200)||cells[0],date:cells.length>1?cells.at(-1):null};
    }).filter(item=>item.value);
    return {state:"ready",history};
  }
  if(section==="Аватары"||section==="Баннеры"){
    const kind=section==="Аватары"?"avatars":"banners";
    const history=Array.from(main.querySelectorAll("img")).filter(visible).map(img=>{
      try{
        let u=new URL(img.currentSrc||img.src,origin);
        if(u.pathname==="/_next/image")u=new URL(u.searchParams.get("url"),origin);
        if(!u.pathname.includes("/attachments/"+kind+"/")&&!u.pathname.includes("/"+kind+"/"+expectedId+"/"))return null;
        return {kind:section==="Аватары"?"Аватар":"Баннер",value:u.href,date:img.closest("figure")?.querySelector("time")?.innerText||null};
      }catch{return null;}
    }).filter(Boolean).slice(0,50);
    return {state:history.length?"ready":"waiting",history};
  }
  return {state:"waiting"};
}
