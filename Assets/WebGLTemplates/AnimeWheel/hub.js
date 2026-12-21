// The Web player supplies the same geometry and palette as the Unity wheel.
// Built-in videos ship with the page. User files stay in the local browser.
(() => {
  'use strict';
  const canvas = document.getElementById('unity-canvas');
  const hub = document.createElement('button');
  hub.id = 'wheel-hub';
  hub.hidden = true;
  hub.setAttribute('aria-label', 'Изменить центр колеса');
  hub.innerHTML = `<span class="hub-clip" hidden><img alt=""></span>
    <span class="hub-pencil"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
      <path d="M4 16L16 4q2-2 4 0t0 4L8 20l-5 1zM14 6l4 4"/></svg></span>`;
  const dialog = document.createElement('dialog');
  dialog.id = 'hub-dialog';
  dialog.setAttribute('aria-labelledby', 'hub-title');
  dialog.innerHTML = `
    <header><h2 id="hub-title">Центр колеса</h2><button class="dismiss" aria-label="Закрыть">×</button></header>
    <nav><button class="counter">Счётчик участников</button><button class="gif">GIF и MP4</button></nav>
    <section>
      <div class="library">
        <h3>GIF и видео</h3>
        <input type="file" accept="image/gif,.gif,video/mp4,.mp4" multiple hidden>
        <button class="upload"><svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true">
          <path d="M4 15v5h16v-5M12 16V3M6 9l6-6 6 6"/></svg>Загрузить GIF или MP4</button>
        <div class="gallery"></div>
        <p>Свои файлы остаются в браузере. Видео повторяются без звука.</p>
      </div>
      <div class="preview">
        <h3>Предпросмотр</h3>
        <div class="mini-wheel"><div class="hub-clip">
          <img alt="" hidden><strong></strong>
        </div></div>
        <label>Масштаб <input type="range" min="50" max="200" value="100"><output>100%</output></label>
      </div>
    </section>
    <footer><span role="alert"></span><button class="cancel">Отмена</button><button class="apply">Применить</button></footer>`;
  document.body.append(hub, dialog);
  const el = selector => dialog.querySelector(selector);
  const fileInput = el('[type=file]'), range = el('[type=range]');
  const gallery = el('.gallery'), alert = el('[role=alert]');
  const library = new Map([
    ['builtin:madara', {name:'Мадара', url:'madara.mp4', video:true, builtIn:true}],
    ['builtin:jackpot', {name:'Казино', url:'jackpot.mp4', video:true, builtIn:true}]
  ]);
  let active = '', draft = '', scale = 100, gifMode = false, busy = false;
  let placement, database, loaded;

  function position() {
    if (!placement) return;
    const {x,y,diameter,bottom} = placement;
    const rect = canvas.getBoundingClientRect();
    const host = document.fullscreenElement || document.body;
    if (hub.parentElement !== host) host.append(hub);
    const size = rect.width * diameter;
    const cut = size / 2 - (bottom - y) * rect.height;
    Object.assign(hub.style, {
      left: rect.left + rect.width * x + 'px', top: rect.top + rect.height * y + 'px',
      width: size + 'px', height: size + 'px',
      clipPath: cut > 0 ? 'inset(-20% -20% ' + cut + 'px -20%)' : 'none'
    });
    hub.hidden = false;
    const video = hub.querySelector('video');
    if (video?.paused) video.play().catch(() => {});
  }
  window.addEventListener('resize', position);
  document.addEventListener('fullscreenchange', position);
  window.AnimeWheelHub = {
    place(x,y,diameter,bottom,count,colors) {
      placement = {x,y,diameter,bottom,count};
      const roles = ['bg','surface','panel','raised','border','text','muted','accent','ink','gold','error','first','orange','pink','second'];
      const values = colors.split(',');
      for (const target of [hub,dialog])
        roles.forEach((role,i) => target.style.setProperty('--hub-' + role, values[i]));
      position();
      loaded ||= load();
    },
    hide() {
      placement = null;
      hub.hidden = true;
      hub.querySelector("video")?.pause();
    }
  };

  function transaction(operation) {
    return new Promise((resolve,reject) => {
      const tx = database.transaction('images','readwrite');
      const result = operation(tx.objectStore('images'));
      tx.oncomplete = () => resolve(result.result);
      tx.onabort = () => reject(tx.error);
    });
  }
  function remember(row) {
    library.set(row.id, {name:row.name, url:URL.createObjectURL(row.file), video:!!row.video});
  }
  async function load() {
    try {
      database = await new Promise((resolve,reject) => {
        const req = indexedDB.open('AnimeWheel.Hub',1);
        req.onupgradeneeded = () => req.result.createObjectStore('images',{keyPath:'id'});
        req.onsuccess = () => resolve(req.result);
        req.onerror = () => reject(req.error);
      });
      const rows = await transaction(store => store.getAll());
      for (const row of rows) {
        if (row.id === 'settings') {
          active = row.selected;
          scale = row.scale;
        } else remember(row);
      }
      if (!library.has(active)) active = '';
      renderHub();
    } catch {
      database = null;
      el('.library p').textContent = 'Хранилище недоступно. Файлы останутся до перезагрузки страницы.';
    }
  }
  function createMedia(entry, thumbnail = false) {
    const media = document.createElement(entry.video ? 'video' : 'img');
    if (entry.video) {
      media.muted = media.defaultMuted = true;
      media.playsInline = media.loop = true;
      media.preload = thumbnail ? 'metadata' : 'auto';
      media.autoplay = !thumbnail;
      media.setAttribute('aria-label',entry.name);
    } else {
      media.alt = entry.name;
      if (thumbnail) media.loading = 'lazy';
    }
    media.src = entry.url + (entry.video && thumbnail ? '#t=0.01' : '');
    return media;
  }
  function showMedia(clip, id, zoom) {
    let media = clip.querySelector('img,video');
    if (media && media.dataset.id !== id) {
      if (media.tagName === 'VIDEO') media.pause();
      media.removeAttribute('src');
      media.remove();
      media = null;
    }
    if (!id) return;
    if (!media) {
      media = createMedia(library.get(id));
      media.dataset.id = id;
      clip.prepend(media);
    }
    media.style.transform = 'scale(' + zoom / 100 + ')';
  }
  function renderHub() {
    const clip = hub.querySelector('.hub-clip');
    clip.hidden = !active;
    showMedia(clip, active, scale);
  }
  function preview() {
    const clip = el('.mini-wheel .hub-clip');
    const show = gifMode && library.has(draft);
    el('.counter').setAttribute('aria-pressed', !gifMode);
    el('.gif').setAttribute('aria-pressed', gifMode);
    el('.library').hidden = !gifMode;
    el('label').hidden = !gifMode;
    el('strong').hidden = show;
    el('strong').textContent = placement?.count || 0;
    showMedia(clip, show ? draft : '', range.value);
    range.disabled = !show;
    el('output').textContent = range.value + '%';
    el('.apply').disabled = busy || (gifMode && !show);
    el('.upload').disabled = busy;
    for (const item of gallery.children) {
      item.firstChild.setAttribute('aria-pressed', item.dataset.id === draft);
      const remove = item.querySelector('.remove');
      if (remove) {
        remove.disabled = busy || item.dataset.id === active;
        remove.title = item.dataset.id === active ? 'Сначала смените центр колеса' : 'Удалить файл';
      }
    }
  }
  function thumbnails() {
    gallery.replaceChildren();
    for (const [id,entry] of library) {
      const tile = document.createElement('div');
      tile.dataset.id = id;
      const button = document.createElement('button');
      button.title = entry.name;
      button.setAttribute('aria-label', entry.name);
      button.append(createMedia(entry, true));
      button.onclick = () => { draft = id; preview(); };
      const remove = document.createElement('button');
      remove.className = 'remove';
      remove.textContent = '×';
      remove.setAttribute('aria-label','Удалить ' + entry.name);
      remove.onclick = async () => {
        if (busy || active === id) return;
        busy = true;
        preview();
        try {
          if (database) await transaction(store => store.delete(id));
          URL.revokeObjectURL(entry.url);
          library.delete(id);
          if (draft === id) draft = library.keys().next().value || '';
          tile.remove();
        } catch { alert.textContent = 'Не удалось удалить файл.'; }
        finally { busy = false; preview(); }
      };
      tile.append(button);
      if (!entry.builtIn) tile.append(remove);
      gallery.append(tile);
    }
    preview();
  }
  async function validate(file) {
    const signature = await file.slice(0,6).text();
    if (await file.slice(4,8).text() === 'ftyp') {
      const video = document.createElement('video');
      video.muted = video.playsInline = true;
      video.preload = 'auto';
      const url = URL.createObjectURL(file);
      let timer;
      try {
        await new Promise((resolve,reject) => {
          timer = setTimeout(reject, 15000);
          video.onloadeddata = () => video.videoWidth && video.videoHeight ? resolve() : reject();
          video.onerror = reject;
          video.src = url;
        });
        return true;
      } finally {
        clearTimeout(timer);
        video.removeAttribute('src');
        video.load();
        URL.revokeObjectURL(url);
      }
    }
    if (signature !== 'GIF87a' && signature !== 'GIF89a') throw Error();
    const img = new Image();
    img.src = URL.createObjectURL(file);
    try { await img.decode(); } finally { URL.revokeObjectURL(img.src); }
  }
  el('.upload').onclick = () => fileInput.click();
  fileInput.onchange = async () => {
    const files = Array.from(fileInput.files);
    fileInput.value = '';
    busy = true;
    preview();
    alert.textContent = '';
    for (const file of files) {
      let video;
      try { video = await validate(file); }
      catch { alert.textContent = 'Выберите GIF или поддерживаемый браузером MP4.'; continue; }
      try {
        const row = {id:crypto.randomUUID(), file, name:file.name, video:!!video};
        if (database) await transaction(store => store.put(row));
        remember(row);
        draft = row.id;
      } catch { alert.textContent = 'Не удалось сохранить файл. Проверьте свободное место.'; }
    }
    busy = false;
    if (!dialog.open) return;
    thumbnails();
    gallery.scrollTop = gallery.scrollHeight;
  };
  hub.onclick = async () => {
    await loaded;
    if (!placement || dialog.open) return;
    draft = active || library.keys().next().value || '';
    gifMode = !!active;
    range.value = scale;
    alert.textContent = '';
    thumbnails();
    dialog.showModal();
  };
  el('.counter').onclick = () => { gifMode = false; preview(); };
  el('.gif').onclick = () => { gifMode = true; preview(); };
  el('.dismiss').onclick = el('.cancel').onclick = () => dialog.close();
  el('.apply').onclick = async () => {
    const settings = {id:'settings', selected:gifMode ? draft : '', scale:Number(range.value)};
    busy = true;
    preview();
    try {
      if (database) await transaction(store => store.put(settings));
      active = settings.selected;
      scale = settings.scale;
      renderHub();
      dialog.close();
    } catch { alert.textContent = 'Не удалось сохранить настройки.'; }
    finally { busy = false; preview(); }
  };
  range.oninput = preview;
  dialog.onclose = () => {
    gallery.replaceChildren();
    showMedia(el('.mini-wheel .hub-clip'), '', 100);
    canvas.focus({preventScroll:true});
  };
  // Do not pass an editor shortcut or a touch on the dialog to the player.
  for (const type of ['keydown','keyup','pointerdown','pointerup','mousedown','mouseup','touchstart','touchend','wheel']) {
    dialog.addEventListener(type, event => event.stopPropagation());
  }
})();
