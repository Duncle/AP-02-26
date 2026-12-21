// The browser owns audio data and playback. Unity polls for metadata only when it changes.
window.AnimeWheelMusic = (() => {
    "use strict";
    // Keep the installed playlist and audio blobs in place after the Pages rename.
    const directory = new URL(".", location.href);
    const musicPath = directory.href === "https://duncle.github.io/AP-02-26_AnimeWheel/"
        ? "/AP-01-26_AnimeWheel/" : directory.pathname;
    const key = "AnimeWheel.music.v1:" + musicPath;
    const audio = new Audio();
    audio.preload = "metadata";
    const state = {
        Tracks: [], Shuffle: false, Selected: "", Message: "", Megabytes: 0, Playing: false, Volume: 70,
        Busy: true, Folders: "webkitdirectory" in document.createElement("input")
    };
    const types = { mp3: "audio/mpeg", wav: "audio/wav", ogg: "audio/ogg" };
    let db, url, context, gain;
    let dirty = false, position = 0, generation = 0, lastSaved = 0;

    function notify(message) {
        if (message !== undefined) state.Message = message;
        dirty = true;
    }

    function save() {
        if (!db) return;
        try {
            localStorage.setItem(key, JSON.stringify({
                selected: state.Selected, shuffle: state.Shuffle, volume: state.Volume, position
            }));
        } catch { /* Playback is still available if the browser blocks preferences. */ }
    }

    function volume(value) {
        state.Volume = Math.max(0, Math.min(100, value));
        if (gain) gain.gain.value = state.Volume / 100;
        else audio.volume = state.Volume / 100;
    }

    // Some mobile browsers ignore the media element volume setter.
    function enableSound() {
        if (!context && window.AudioContext) {
            audio.volume = 0.5;
            if (audio.volume !== 0.5) {
                context = new AudioContext();
                gain = context.createGain();
                context.createMediaElementSource(audio).connect(gain).connect(context.destination);
            }
            volume(state.Volume);
        }
        if (context?.state === "suspended") context.resume().catch(() => {});
    }

    function openDatabase() {
        return new Promise((resolve, reject) => {
            const req = indexedDB.open(key, 1);
            req.onupgradeneeded = () => {
                req.result.createObjectStore("tracks", { keyPath: "Id" });
                req.result.createObjectStore("audio");
            };
            req.onsuccess = () => resolve(req.result);
            req.onerror = () => reject(req.error);
        });
    }

    function read(store, id) {
        return new Promise((resolve, reject) => {
            const objectStore = db.transaction(store).objectStore(store);
            const req = id ? objectStore.get(id) : objectStore.getAll();
            req.onsuccess = () => resolve(req.result);
            req.onerror = () => reject(req.error);
        });
    }

    // Commit the audio and its metadata together, including on quota failures.
    function write(track, blob) {
        return new Promise((resolve, reject) => {
            const tx = db.transaction(["tracks", "audio"], "readwrite");
            tx.oncomplete = resolve;
            tx.onabort = () => reject(tx.error);
            const tracks = tx.objectStore("tracks");
            const files = tx.objectStore("audio");
            if (blob) {
                files.put(blob, track.Id);
                tracks.put(track);
            } else {
                tracks.delete(track.Id);
                files.delete(track.Id);
            }
        });
    }

    function clearSource() {
        generation++;
        audio.pause();
        audio.removeAttribute("src");
        audio.load();
        if (url) URL.revokeObjectURL(url);
        url = null;
        state.Playing = false;
    }

    async function select(id, start = 0, play = false) {
        clearSource();
        const token = generation;
        state.Selected = id;
        position = start;
        notify();
        save();
        if (!id) return;
        const blob = await read("audio", id);
        if (token !== generation) return;
        if (!blob) {
            notify("Трек недоступен. Добавьте файл ещё раз.");
            return;
        }
        audio.src = url = URL.createObjectURL(blob);
        if (start > 0) audio.currentTime = start;
        if (play) await resume();
    }

    async function resume() {
        if (!url) return;
        const token = generation;
        try {
            await audio.play();
        } catch (error) {
            if (error.name !== "AbortError" && token === generation)
                notify(error.name === "NotAllowedError" ? "Нажмите «Воспроизвести» ещё раз." : "Не удалось воспроизвести трек.");
        }
    }

    audio.onplaying = () => { state.Playing = true; notify(); };
    audio.onpause = () => {
        if (!audio.paused) return;
        state.Playing = false;
        save();
        notify();
    };
    audio.ontimeupdate = () => {
        if (!url || audio.readyState === 0) return;
        position = audio.currentTime;
        if (Date.now() - lastSaved > 3000) {
            save();
            lastSaved = Date.now();
        }
    };
    audio.onerror = () => {
        if (url) notify("Браузер не смог воспроизвести трек.");
    };
    // Keep a separate playback order so the library and exported ZIP stay in import order.
    let queue = [];
    function step(offset) {
        if (!state.Tracks.length) return;
        let order = state.Tracks;
        if (state.Shuffle) {
            if (queue.length !== order.length || !queue.some(t => t.Id === state.Selected)) {
                queue = order.filter(t => t.Id !== state.Selected);
                for (let i = queue.length - 1; i > 0; --i) {
                    const j = Math.floor(Math.random() * (i + 1));
                    [queue[i], queue[j]] = [queue[j], queue[i]];
                }
                queue.unshift(order.find(t => t.Id === state.Selected));
            }
            order = queue;
        }
        const index = order.findIndex(t => t.Id === state.Selected);
        select(order[(index + offset + order.length) % order.length].Id, 0, true).catch(failure);
    }

    audio.onended = () => {
        const index = state.Tracks.findIndex(t => t.Id === state.Selected);
        if (index < 0) return;
        if (state.Tracks.length === 1) {
            position = audio.currentTime = 0;
            save();
        } else {
            step(1);
        }
    };
    window.addEventListener("pagehide", save);

    function duration(blob) {
        return new Promise((resolve, reject) => {
            const probe = new Audio();
            const source = URL.createObjectURL(blob);
            const timer = setTimeout(() => finish(0), 15000);
            function finish(seconds) {
                clearTimeout(timer);
                probe.onerror = probe.onloadedmetadata = null;
                probe.removeAttribute("src");
                probe.load();
                URL.revokeObjectURL(source);
                if (Number.isFinite(seconds) && seconds > 0) resolve(seconds);
                else reject(new Error("unsupported"));
            }
            probe.preload = "metadata";
            probe.onloadedmetadata = () => finish(probe.duration);
            probe.onerror = () => finish(0);
            probe.src = source;
        });
    }

    async function importTracks(files) {
        navigator.storage?.persist?.().catch(() => {});
        const failures = [];
        let added = 0;
        for (const file of files) {
            const ext = file.name.split(".").pop().toLowerCase();
            const title = file.name.replace(/\.[^.]*$/, "").trim();
            try {
                if (!Object.hasOwn(types, ext) || !file.size || !title) throw new Error("format");
                const blob = file.slice(0, file.size, types[ext]);
                const track = {
                    Id: crypto.randomUUID(), Title: title, Extension: "." + ext,
                    Duration: await duration(blob), Size: blob.size,
                    Order: (state.Tracks.at(-1)?.Order || 0) + 1
                };
                await write(track, blob);
                state.Tracks.push(track);
                added++;
                if (!state.Selected) await select(track.Id);
            } catch (error) {
                if (error?.name === "QuotaExceededError") {
                    failures.unshift(file.name + " — недостаточно места в браузере.");
                    break;
                }
                failures.push(file.name);
            }
        }
        notify("Добавлено " + added + " из " + files.length +
            (failures.length ? ". Не удалось добавить: " + failures.slice(0, 4).join(", ") +
                (failures.length > 4 ? " и ещё " + (failures.length - 4) : "") : ""));
    }

    async function move(id, destination) {
        const source = state.Tracks.findIndex(track => track.Id === id);
        if (source < 0 || !Number.isInteger(destination) || destination < 0 ||
            destination >= state.Tracks.length || destination === source) return;
        const ordered = state.Tracks.slice();
        ordered.splice(destination, 0, ordered.splice(source, 1)[0]);
        const updated = ordered.map((track, i) => ({ ...track, Order: i + 1 }));
        await new Promise((resolve, reject) => {
            const tx = db.transaction("tracks", "readwrite");
            tx.oncomplete = resolve;
            tx.onabort = () => reject(tx.error);
            const store = tx.objectStore("tracks");
            for (const track of updated) store.put(track);
        });
        state.Tracks = updated;
    }

    async function remove(id) {
        const index = state.Tracks.findIndex(t => t.Id === id);
        if (index < 0) return;
        await write(state.Tracks[index], null);
        queue = [];
        state.Tracks.splice(index, 1);
        if (id === state.Selected) {
            const next = state.Tracks[index] || state.Tracks[0];
            await select(next?.Id || "", 0, state.Playing);
        }
        notify("");
    }

    async function initialize() {
        db = await openDatabase();
        state.Tracks = (await read("tracks")).sort((a, b) => a.Order - b.Order);
        let settings;
        try { settings = JSON.parse(localStorage.getItem(key)); } catch {}
        state.Shuffle = settings?.shuffle === true;
        volume(Number.isFinite(settings?.volume) ? settings.volume : 70);
        const selected = state.Tracks.find(t => t.Id === settings?.selected);
        const offset = selected && settings.position > 0 && settings.position < selected.Duration ? settings.position : 0;
        await select((selected || state.Tracks[0])?.Id || "", offset);
    }

    // The portable archive stores original audio without recompression. Stream each file in chunks.
    async function exportZip() {
        if (!state.Tracks.length) return;
        if (state.Tracks.reduce((sum, t) => sum + t.Size + 1024, 0) >= 0xffffffff ||
            state.Tracks.length >= 65535) {
            notify("Медиатека превышает размер обычного ZIP (4 ГБ).");
            return;
        }
        const parts = [];
        const zip = new fflate.Zip((error, chunk) => {
            if (error) throw error;
            parts.push(new Blob([chunk]));
        });
        let index = 0;
        for (const track of state.Tracks) {
            const blob = await read("audio", track.Id);
            const name = track.Title.replace(/[\\/:*?"<>|]/g, "_") + track.Extension;
            const entry = new fflate.ZipPassThrough("AnimeWheel/" + (++index) + "/" + name);
            zip.add(entry);
            for (let offset = 0; offset < blob.size; offset += 1048576) {
                const end = Math.min(offset + 1048576, blob.size);
                entry.push(new Uint8Array(await blob.slice(offset, end).arrayBuffer()), end === blob.size);
            }
        }
        zip.end();
        const link = document.createElement("a");
        link.href = URL.createObjectURL(new Blob(parts, { type: "application/zip" }));
        link.download = "AnimeWheel-Music.zip";
        document.body.appendChild(link);
        link.click();
        link.remove();
        setTimeout(() => URL.revokeObjectURL(link.href), 60000);
        notify("Архив с треками подготовлен.");
    }

    async function importZip(blob) {
        const files = [];
        let pending = 0;
        const zip = new fflate.Unzip(entry => {
            if (entry.compression !== 0 || !/^AnimeWheel\/\d+\/[^/]+\.(mp3|wav|ogg)$/i.test(entry.name)) return;
            const chunks = [];
            pending++;
            entry.ondata = (error, chunk, last) => {
                if (error) throw error;
                chunks.push(new Blob([chunk]));
                if (last) {
                    pending--;
                    files.push(new File(chunks, entry.name.split("/").pop()));
                }
            };
            entry.start();
        });
        for (let offset = 0; offset < blob.size; offset += 1048576) {
            const end = Math.min(offset + 1048576, blob.size);
            zip.push(new Uint8Array(await blob.slice(offset, end).arrayBuffer()), end === blob.size);
        }
        if (pending || !files.length) throw new Error("archive");
        await importTracks(files);
    }

    function pick(action) {
        const input = document.createElement("input");
        input.type = "file";
        input.multiple = action !== "archive";
        input.accept = action === "archive" ? ".zip" : ".mp3,.ogg,.wav";
        if (action === "folder") input.webkitdirectory = true;
        input.onchange = () => {
            let files = Array.from(input.files);
            if (!files.length || state.Busy) return;
            if (action === "folder")
                files = files.filter(f => /\.(mp3|wav|ogg)$/i.test(f.name))
                    .sort((a, b) => a.webkitRelativePath.localeCompare(b.webkitRelativePath));
            if (!files.length) return notify("В папке нет файлов MP3, WAV или OGG.");
            if (action === "archive")
                run("Читаем ZIP…", () => importZip(files[0]), "Выберите ZIP, созданный в разделе «Музыка».");
            else
                run("Добавляем треки…", () => importTracks(files));
        };
        input.click();
    }

    function failure() {
        notify("Не удалось прочитать или сохранить музыку. Проверьте доступ к данным сайта и свободное место.");
    }

    async function run(message, operation, errorMessage) {
        state.Busy = true;
        notify(message);
        try { await operation(); }
        catch { errorMessage ? notify(errorMessage) : failure(); }
        finally { state.Busy = false; notify(); }
    }

    function command(action, id, value) {
        switch (action) {
            case "init": run("", initialize); break;
            case "shuffle":
                state.Shuffle = !state.Shuffle;
                queue = [];
                save();
                notify();
                break;
            case "previous":
            case "next":
                enableSound();
                step(action === "next" ? 1 : -1);
                break;
            case "play":
                enableSound();
                if (id !== state.Selected || !url) select(id, 0, true).catch(failure);
                else {
                    if (value) position = audio.currentTime = 0;
                    resume();
                }
                break;
            case "pause": audio.pause(); break;
            case "volume": volume(value); break;
            case "seek": if (url) position = audio.currentTime = value; break;
            case "save": save(); break;
            case "dispose": save(); clearSource(); db?.close(); db = null; break;
            default:
                if (state.Busy || !db) return;
                if (action === "move") run("", () => move(id, value));
                else if (action === "remove") run("", () => remove(id));
                else if (action === "export") run("Готовим ZIP…", exportZip);
                else pick(action);
        }
    }

    return {
        command,
        position: () => position,
        changes() {
            if (!dirty) return null;
            dirty = false;
            state.Megabytes = state.Tracks.reduce((sum, track) => sum + track.Size, 0) / 1048576;
            return JSON.stringify(state);
        }
    };
})();
