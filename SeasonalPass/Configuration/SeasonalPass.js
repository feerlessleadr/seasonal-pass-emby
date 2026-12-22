define(['baseView', 'loading', 'toast'], function (BaseView, loading, toast) {
    'use strict';

    const pluginId = 'c23ebe2c-4898-4d05-812e-63ab06f11886';
    const REVIEW_UNITS = 25;   // series groups and single titles shown per page
    const REVIEW_FETCH = 500;  // most the server sends in one request
    const KNOWN_HOLIDAYS = ['christmas', 'halloween', 'thanksgiving']; // the holidays the rules know how to recognise
    const ICONS = { christmas: '🎄', halloween: '🎃', thanksgiving: '🦃', easter: '🐣', valentines: '💝' };
    const LAYOUT_HINT = {
        TwoRows: 'Movies and Episodes each get their own row.',
        OneRow: 'Movies and episodes share one mixed row.'
    };

    function el(tag, attrs, text) {
        const e = document.createElement(tag);
        Object.keys(attrs || {}).forEach((k) => e.setAttribute(k, attrs[k]));
        if (text !== undefined) { e.textContent = text; }
        return e;
    }

    // The words that made the scan flag a title, read from reasons such as: overview: related term ("ghost")
    function matchedTerms(reasons) {
        const out = [];
        (reasons || []).forEach((r) => {
            const m = /\("([^"]+)"\)\s*$/.exec(String(r));
            if (m && out.indexOf(m[1]) < 0) { out.push(m[1]); }
        });
        return out;
    }

    // Text with the matched words picked out in <mark>. Built from text nodes only, never from HTML.
    function highlighted(text, terms) {
        const frag = document.createDocumentFragment();
        const s = String(text || '');
        if (!terms || terms.length === 0 || !s) { frag.appendChild(document.createTextNode(s)); return frag; }
        const rx = new RegExp('\\b(?:' + terms.map((t) => t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('|') + ')', 'gi');
        let last = 0;
        let m;
        while ((m = rx.exec(s)) !== null) {
            if (m[0].length === 0) { rx.lastIndex++; continue; }
            if (m.index > last) { frag.appendChild(document.createTextNode(s.slice(last, m.index))); }
            frag.appendChild(el('mark', {}, m[0]));
            last = m.index + m[0].length;
        }
        if (last < s.length) { frag.appendChild(document.createTextNode(s.slice(last))); }
        return frag;
    }

    // Emby writes a tag change into a .nfo file next to the media when the library saves metadata locally.
    function savesNfo(lib) { return !!(lib.LibraryOptions && lib.LibraryOptions.SaveLocalMetadata); }

    function parseDay(s) { const p = String(s).split('-'); return new Date(+p[0], +p[1] - 1, +p[2]); }
    function fmtDay(d) { return d.toLocaleDateString(undefined, { month: 'short', day: 'numeric' }); }
    function daysBetween(a, b) { return Math.round((b - a) / 86400000); }
    function inDays(n) {
        if (n <= 0) { return 'today'; }
        if (n === 1) { return 'tomorrow'; }
        if (n < 60) { return 'in ' + n + ' days'; }
        return 'in ' + Math.round(n / 30) + ' months';
    }

    // A per-person copy of a plugin-wide dropdown with a first choice meaning "same as everyone" (empty value).
    function ownSelect(source, cls, sameLabel, value, label) {
        const sel = document.createElement('select');
        sel.className = 'sp-input ' + cls;
        sel.setAttribute('aria-label', label);
        const first = document.createElement('option');
        first.value = '';
        first.textContent = sameLabel;
        sel.appendChild(first);
        Array.prototype.forEach.call(source.options, (o) => {
            const c = document.createElement('option');
            c.value = o.value;
            c.textContent = o.textContent;
            sel.appendChild(c);
        });
        sel.value = value ? String(value) : '';
        return sel;
    }

    function switchBox(cls, dataId, checked, label) {
        const input = el('input', { type: 'checkbox', class: 'sp-switch ' + cls, 'aria-label': label });
        if (dataId !== undefined) { input.setAttribute('data-id', dataId); }
        input.checked = !!checked;
        return input;
    }

    // A pill that toggles a library on or off. Extra "badge" text marks libraries that write .nfo files.
    function chip(cls, dataId, text, checked, badge) {
        const lab = el('label', { class: 'sp-chip' });
        const input = el('input', { type: 'checkbox', class: cls, 'data-id': dataId });
        input.checked = !!checked;
        const face = el('span', {}, text);
        if (badge) { face.appendChild(el('small', { title: 'This library saves metadata next to its media, so tagging writes a .nfo file' }, badge)); }
        lab.appendChild(input);
        lab.appendChild(face);
        return lab;
    }

    // A segmented control: one button pressed at a time; the value lives in data-value on the wrapper.
    function setSeg(wrap, value) {
        wrap.setAttribute('data-value', value);
        Array.prototype.forEach.call(wrap.querySelectorAll('button'), (b) => b.setAttribute('aria-pressed', String(b.getAttribute('data-value') === value)));
    }
    function fillSeg(wrap, options, value) {
        wrap.textContent = '';
        options.forEach((o) => {
            const b = el('button', { type: 'button', 'data-value': o.value });
            if (o.icon) { const ic = el('span', { class: 'sp-ico ' + o.icon }); ic.appendChild(el('i')); if (o.icon === 'two') { ic.appendChild(el('i')); } b.appendChild(ic); }
            b.appendChild(el('span', { class: 'sp-seg-label' }, o.label));
            b.addEventListener('click', () => {
                if (wrap.getAttribute('data-value') === o.value) { return; }
                setSeg(wrap, o.value);
                wrap.dispatchEvent(new Event('change', { bubbles: true }));
            });
            wrap.appendChild(b);
        });
        setSeg(wrap, value);
    }

    // Does this person's account reach this library? Emby stores folder access as library GUIDs in the user's policy.
    function canOpen(user, lib) {
        const p = user.Policy;
        if (!p || p.EnableAllFolders !== false) { return true; }
        const allowed = (p.EnabledFolders || []).map((x) => String(x).toLowerCase());
        return allowed.indexOf(String(lib.Guid || '').toLowerCase()) >= 0;
    }

    return class extends BaseView {
        constructor(view, params) {
            super(view, params);
            this.config = null;
            this.status = null;
            this.users = [];
            this.libraries = [];
            this.hidden = {};
            this.dirty = false;
            this.reviewPage = 0;
            this.review = { status: 'Pending', all: [] };
            this.sel = new Set();
            this.groupOpen = {};
            this.groupAll = null;
            this.evidenceShown = true;
            this.expanded = new Set();     // rows opened one by one
            this.expandAll = false;        // every row opened at once
            this.detailCache = {};         // ItemId -> Emby item, or null when Emby no longer has it
            this.detailPending = {};
            this.detailFailed = false;
            this.holidayCache = {};        // ItemId -> every holiday tag for that title (null when Emby no longer has it)
            this.holidayPending = {};
            this.holidayFailed = false;
            this.undo = null;
            const q = (s) => view.querySelector(s);

            q('#spSave').addEventListener('click', () => this.save(false));
            q('#spScan').addEventListener('click', () => this.save(true));
            q('#spRowCheck').addEventListener('click', () => this.checkRows());

            // tabs
            Array.prototype.forEach.call(view.querySelectorAll('.sp-tab'), (t) => t.addEventListener('click', () => this.showTab(t.getAttribute('data-tab'))));
            q('#spStatPendingTile').addEventListener('click', () => this.showTab('review'));
            Array.prototype.forEach.call(view.querySelectorAll('[data-jump]'), (b) => b.addEventListener('click', () => this.showTab(b.getAttribute('data-jump'))));

            // review
            fillSeg(q('#spReviewStatus'), [
                { value: 'Pending', label: 'Waiting for review' }, { value: 'Approved', label: 'Approved' }, { value: 'Rejected', label: 'Rejected' }, { value: 'Auto', label: 'Auto-tagged' }], 'Pending');
            const again = () => { this.hideUndo(); this.loadReview(); };
            q('#spReviewStatus').addEventListener('change', again);
            q('#spReviewHoliday').addEventListener('change', again);
            q('#spReviewType').addEventListener('change', again);
            q('#spRowPlace').addEventListener('change', () => { q('#spRowsBeforeField').hidden = q('#spRowPlace').value !== 'After'; });
            const turn = (d) => { this.reviewPage = Math.max(0, this.reviewPage + d); this.renderReview(); q('#spReviewBar').scrollIntoView({ block: 'nearest' }); };
            Array.prototype.forEach.call(view.querySelectorAll('.spPrev'), (b) => b.addEventListener('click', () => turn(-1)));
            Array.prototype.forEach.call(view.querySelectorAll('.spNext'), (b) => b.addEventListener('click', () => turn(1)));
            q('#spReviewApprove').addEventListener('click', () => this.decide(Array.from(this.sel), true));
            q('#spReviewReject').addEventListener('click', () => this.decide(Array.from(this.sel), false));
            q('#spReviewRescan').addEventListener('click', () => this.rescan(Array.from(this.sel), false));
            q('#spReviewBack').addEventListener('click', () => this.rescan(Array.from(this.sel), true));
            q('#spReviewMove').addEventListener('click', () => this.moveHoliday(Array.from(this.sel), q('#spReviewMoveTo').value));
            q('#spReviewClear').addEventListener('click', () => { this.sel = new Set(); this.updateSelection(); });
            q('#spReviewSelectAll').addEventListener('click', () => { this.sel = new Set(this.review.all.map((e) => this.reviewKey(e))); this.updateSelection(); });
            q('#spReviewPick').addEventListener('click', () => this.pickBySureness());
            q('#spReviewUndoBtn').addEventListener('click', () => this.undoLast());
            q('#spReviewAll').addEventListener('change', (e) => this.toggleKeys(this.reviewPageKeys || [], e.target.checked));
            q('#spReviewDetails').addEventListener('click', (e) => {
                this.evidenceShown = !this.evidenceShown;
                e.currentTarget.textContent = this.evidenceShown ? 'Hide evidence' : 'Show evidence';
                e.currentTarget.setAttribute('aria-pressed', String(this.evidenceShown));
                q('#spReviewList').setAttribute('data-evidence', this.evidenceShown ? 'show' : 'hide');
            });
            q('#spReviewMore').addEventListener('click', () => {
                this.expandAll = !this.expandAll;
                if (!this.expandAll) { this.expanded = new Set(); }
                this.detailFailed = false;
                this.applyExpansion();
            });
            q('#spReviewGroups').addEventListener('click', () => {
                this.groupAll = this.groupAll !== true;
                this.groupOpen = {};
                this.renderReview();
            });
            // one set of listeners on the list covers every row and group, however often it is redrawn
            const list = q('#spReviewList');
            list.addEventListener('change', (e) => {
                const t = e.target;
                if (t.classList.contains('spReviewPick')) { this.toggleKeys([t.getAttribute('data-id')], t.checked); }
                if (t.classList.contains('spGroupPick')) { this.toggleKeys(t.closest('.sp-group')._keys, t.checked); }
            });
            list.addEventListener('click', (e) => {
                const b = e.target.closest ? e.target.closest('button') : null;
                if (!b) { return; }
                e.preventDefault();
                if (b.classList.contains('spRowMore')) {
                    const key = b.closest('.sp-review-entry').getAttribute('data-key');
                    if (this.isExpanded(key)) { this.expanded.delete(key); if (this.expandAll) { this.expandAll = false; this.view.querySelectorAll('.sp-review-entry').forEach((en) => { if (en !== b.closest('.sp-review-entry')) { this.expanded.add(en.getAttribute('data-key')); } }); } } else { this.expanded.add(key); }
                    this.detailFailed = false;
                    this.applyExpansion();
                    return;
                }
                if (b.classList.contains('spHolNo') || b.classList.contains('spHolOk') || b.classList.contains('spHolBack')) {
                    this.holidayAction(b.getAttribute('data-id'), b.getAttribute('data-holiday'), b.classList.contains('spHolNo') ? 'no' : b.classList.contains('spHolOk') ? 'ok' : 'back');
                    return;
                }
                if (b.classList.contains('spMoveOne')) {
                    const sel = b.parentNode.querySelector('select');
                    this.moveHoliday([b.getAttribute('data-key')], sel ? sel.value : '');
                    return;
                }
                if (b.classList.contains('spRescanOne')) { this.rescan([b.getAttribute('data-key')], false); return; }
                if (b.classList.contains('spRowBack')) { this.rescan([b.getAttribute('data-key')], true); return; }
                if (b.classList.contains('spGroupBack')) { this.rescan(b.closest('.sp-group')._keys.slice(), true); return; }
                if (b.classList.contains('spRowOk') || b.classList.contains('spRowNo')) { this.decide([b.getAttribute('data-key')], b.classList.contains('spRowOk')); return; }
                const g = b.closest('.sp-group');
                if (!g) { return; }
                if (b.classList.contains('spGroupOk') || b.classList.contains('spGroupNo')) { this.decide(g._keys.slice(), b.classList.contains('spGroupOk')); return; }
                if (b.classList.contains('spGroupToggle')) {
                    const open = g.getAttribute('data-open') !== 'true';
                    this.groupOpen[g.getAttribute('data-gkey')] = open;
                    g.setAttribute('data-open', String(open));
                    b.setAttribute('aria-expanded', String(open));
                    if (open) { this.ensureDetails(); }
                }
            });
            // anything changed in the settings panels marks the page as having unsaved changes
            const settingsArea = '[data-panel="holidays"],[data-panel="people"],[data-panel="library"],#spBanner';
            const onEdit = (e) => {
                const t = e.target;
                if (!t || !t.closest || !t.closest(settingsArea)) { return; }
                if (t.id === 'spDryRun') { this.updateBanner(); }
                if (t.classList.contains('spLib')) { this.renderAllHideChips(); }
                if (t.classList.contains('spUserShow')) { this.rememberHidden(t); }
                if (t.classList.contains('spUserLevel')) { this.updateUserNotes(); }
                if (t.classList.contains('spUserOn')) { t.closest('.sp-user').setAttribute('data-on', String(t.checked)); this.updateUserNotes(); }
                if (t.classList.contains('spHoliday') || t.classList.contains('spLayout')) { this.updateHolidayCards(); }
                if (t.id === 'spTmdbToken' || t.id === 'spTmdbClear') { this.updateTokenHint(); }
                this.updateGuide();
                this.setDirty(true);
            };
            view.addEventListener('change', onEdit);
            view.addEventListener('input', onEdit);
        }

        showTab(name) {
            const v = this.view;
            Array.prototype.forEach.call(v.querySelectorAll('.sp-tab'), (t) => t.setAttribute('aria-selected', String(t.getAttribute('data-tab') === name)));
            Array.prototype.forEach.call(v.querySelectorAll('.sp-panel'), (p) => { p.hidden = p.getAttribute('data-panel') !== name; });
        }

        setDirty(on) {
            this.dirty = on;
            const d = this.view.querySelector('#spDirty');
            d.setAttribute('data-dirty', String(on));
            d.textContent = on ? 'You have unsaved changes' : 'All changes saved';
        }

        updateBanner() {
            const v = this.view;
            const dry = v.querySelector('#spDryRun').checked;
            const b = v.querySelector('#spBanner');
            b.setAttribute('data-mode', dry ? 'dry' : 'live');
            v.querySelector('#spBannerIcon').textContent = dry ? '🧪' : '🟢';
            v.querySelector('#spBannerTitle').textContent = dry ? 'Dry run is on' : 'Live: changes are being made';
            v.querySelector('#spBannerText').textContent = dry
                ? 'Safe mode. A scan only reports what it would tag. No tag is written and no home screen row is added, removed or moved. To go live: turn this off, Save, then click Save and scan now.'
                : 'Scans write the holiday tags (turning this off writes none by itself; the next scan does), and rows switch on and off with the calendar for the people you ticked.';
            this.updateGuide();
        }

        updateGuide() {
            const v = this.view;
            if (!v.querySelector('#spGuide')) { return; }
            const dry = v.querySelector('#spDryRun').checked;
            const people = v.querySelectorAll('.spUserOn:checked').length;
            const s = this.status || {};
            const l = s.LastScan || {};
            const scanned = !!l.AtUtc && l.AtUtc.indexOf('0001') !== 0;
            const tagged = (s.Holidays || []).reduce((n, h) => n + (h.Tagged || 0), 0);
            const libs = v.querySelectorAll('.spLib:checked').length;
            const done = { spStepPeople: people > 0, spStepLibs: libs > 0, spStepDry: scanned, spStepLive: !dry && scanned && !l.DryRun, spStepAuto: !dry && people > 0 && tagged > 0 };
            Object.keys(done).forEach((id) => v.querySelector('#' + id).setAttribute('data-done', String(done[id])));
            v.querySelector('#spStepPeopleNow').textContent = people ? people + ' chosen.' : 'None chosen yet.';
            const required = ['spStepPeople', 'spStepDry', 'spStepLive'];
            const n = required.filter((id) => done[id]).length;
            v.querySelector('#spGuideProgress').textContent = n === required.length ? 'All set up' : n + ' of ' + required.length + ' required steps done';
            if (this.status && !this.guideChecked) { this.guideChecked = true; v.querySelector('#spGuide').open = n < required.length; }
        }

        updateTokenHint() {
            const v = this.view;
            const has = !!this.config.TmdbToken;
            const clear = v.querySelector('#spTmdbClear').checked;
            const typed = v.querySelector('#spTmdbToken').value.trim();
            let text;
            if (clear) { text = 'The saved token will be removed when you save.'; }
            else if (typed) { text = has ? 'This new token replaces the saved one when you save.' : 'This token is saved when you save.'; }
            else if (has) { text = 'A token is saved on the server. Leave this blank to keep it, or type a new one to replace it.'; }
            else { text = 'No token saved yet. The token is stored only in this server plugin settings and is never shown again.'; }
            v.querySelector('#spTmdbSaved').textContent = text;
            v.querySelector('#spTmdbClearRow').hidden = !has;
        }

        // ---- libraries and people ----

        scannedIds() {
            return Array.prototype.map.call(this.view.querySelectorAll('.spLib:checked'), (x) => x.getAttribute('data-id'));
        }

        // The libraries this person can open that are also being scanned (nothing selected means every library is scanned).
        userLibraries(user) {
            const scan = this.scannedIds();
            return this.libraries.filter((l) => canOpen(user, l) && (scan.length === 0 || scan.indexOf(String(l.ItemId)) >= 0));
        }

        rememberHidden(input) {
            const card = input.closest('.sp-user');
            const id = card.getAttribute('data-id');
            const set = this.hidden[id] || (this.hidden[id] = new Set());
            // A checked library is shown in this person's rows; an unchecked one is left out (stored as a hidden library).
            if (input.checked) { set.delete(input.getAttribute('data-id')); } else { set.add(input.getAttribute('data-id')); }
        }

        renderHideChips(card) {
            const user = this.users.filter((u) => u.Id === card.getAttribute('data-id'))[0];
            const box = card.querySelector('.spHideBox');
            box.textContent = '';
            const libs = this.userLibraries(user);
            const set = this.hidden[user.Id] || (this.hidden[user.Id] = new Set());
            libs.forEach((l) => box.appendChild(chip('spUserShow', String(l.ItemId), l.Name, !set.has(String(l.ItemId)))));
            const note = card.querySelector('.spHideNote');
            if (libs.length > 0) {
                note.textContent = 'These are the scanned libraries this person can open. Uncheck one to leave it out of this person\'s holiday rows only. The titles stay tagged and everyone else still sees them. For example, uncheck a 4K library to keep it off a child\'s rows.';
            } else if (this.libraries.some((l) => canOpen(user, l))) {
                note.textContent = 'This person cannot open any of the libraries being scanned, so they will not get seasonal rows.';
            } else {
                note.textContent = 'This person cannot open any library, so they will not get seasonal rows.';
            }
            card.setAttribute('data-empty', String(libs.length === 0));
        }

        renderAllHideChips() {
            Array.prototype.forEach.call(this.view.querySelectorAll('.sp-user'), (c) => this.renderHideChips(c));
            this.updateUserNotes();
        }

        updateUserNotes() {
            Array.prototype.forEach.call(this.view.querySelectorAll('.sp-user'), (c) => {
                const on = c.querySelector('.spUserOn').checked;
                const empty = c.getAttribute('data-empty') === 'true';
                c.querySelector('.sp-user-sub').textContent = !on ? 'No seasonal rows' : (empty ? 'Has no scanned library to show rows from' : 'Gets seasonal rows');
                const lvl = c.querySelector('.spUserLevel').getAttribute('data-value');
                c.querySelector('.spLevelHint').textContent = lvl === 'Everything' ? 'Every holiday title this person can open.' : 'Only titles rated at or under the family limit (set on the Libraries and filters tab).';
            });
        }

        render(users, libraries, ratings) {
            const v = this.view;
            const c = this.config;
            this.users = users;
            this.libraries = libraries;
            v.querySelector('#spDryRun').checked = !!c.DryRun;
            v.querySelector('#spTagPrefix').value = c.TagPrefix || 'holiday-';
            v.querySelector('#spRowPlace').value = c.RowPlacement || 'End';
            v.querySelector('#spRowsBefore').value = String(c.RowsBefore > 0 ? c.RowsBefore : 3);
            v.querySelector('#spRowSort').value = c.RowSortOrder || 'Random';
            v.querySelector('#spRowPlayed').value = c.RowPlayed || 'All';
            v.querySelector('#spRowsBeforeField').hidden = v.querySelector('#spRowPlace').value !== 'After';
            v.querySelector('#spUnrated').checked = !!c.UnratedIsFamily;
            v.querySelector('#spHorror').checked = c.ExcludeHorrorFromFamily !== false;
            v.querySelector('#spUseTmdb').checked = !!c.UseTmdb;
            v.querySelector('#spTmdbToken').value = '';
            v.querySelector('#spTmdbClear').checked = false;
            this.updateBanner();
            this.updateGuide();
            this.updateTokenHint();

            // libraries to scan
            const scan = new Set((c.IncludedLibraryIds || []).map(String));
            const libBox = v.querySelector('#spLibraries');
            libBox.textContent = '';
            libraries.forEach((l) => libBox.appendChild(chip('spLib', String(l.ItemId), l.Name, scan.has(String(l.ItemId)), savesNfo(l) ? '.nfo' : '')));
            v.querySelector('#spNfoNote').hidden = !libraries.some(savesNfo);

            // family rating
            const sel = v.querySelector('#spFamilyRating');
            sel.textContent = '';
            const seen = new Set();
            ratings.slice().sort((a, b) => a.Value - b.Value).forEach((r) => {
                if (seen.has(r.Name)) { return; }
                seen.add(r.Name);
                sel.appendChild(el('option', { value: r.Name }, r.Name));
            });
            sel.value = c.FamilyMaxRating || 'PG';

            // people
            const byId = {};
            (c.Users || []).forEach((u) => { byId[String(u.UserId).toLowerCase()] = u; });
            const userBox = v.querySelector('#spUsers');
            userBox.textContent = '';
            this.hidden = {};
            if (users.length === 0) { userBox.appendChild(el('div', { class: 'sp-empty' }, 'No users found.')); }
            users.forEach((u) => {
                const s = byId[String(u.Id).toLowerCase()];
                this.hidden[u.Id] = new Set(s ? (s.HiddenLibraryIds || []).map(String) : []);
                const card = el('div', { class: 'sp-card sp-user spUserRow', 'data-id': u.Id, 'data-on': String(!!s) });
                const head = el('header');
                head.appendChild(el('span', { class: 'sp-avatar', 'aria-hidden': 'true' }, (u.Name || '?').charAt(0).toUpperCase()));
                const who = el('div', { class: 'sp-grow' });
                who.appendChild(el('h3', {}, u.Name));
                who.appendChild(el('div', { class: 'sp-sub sp-user-sub' }, ''));
                head.appendChild(who);
                head.appendChild(switchBox('spUserOn', u.Id, !!s, 'Seasonal rows for ' + u.Name));
                card.appendChild(head);

                const body = el('div', { class: 'sp-body' });
                body.appendChild(el('div', { class: 'sp-fieldlabel' }, 'What they see'));
                const level = el('div', { class: 'sp-seg spUserLevel' });
                fillSeg(level, [{ value: 'Everything', label: 'Everything' }, { value: 'FamilyOnly', label: 'Family friendly only' }], s && s.Content === 'Everything' ? 'Everything' : 'FamilyOnly');
                body.appendChild(level);
                body.appendChild(el('div', { class: 'sp-hint spLevelHint' }));
                body.appendChild(el('div', { class: 'sp-fieldlabel' }, 'Libraries in their rows'));
                body.appendChild(el('div', { class: 'sp-chips spHideBox' }));
                body.appendChild(el('div', { class: 'sp-hint spHideNote' }));
                body.appendChild(el('div', { class: 'sp-fieldlabel' }, 'Order of the titles in their rows'));
                body.appendChild(ownSelect(v.querySelector('#spRowSort'), 'spUserSort', 'Same as everyone', s && s.RowSortOrder, 'Order of the titles for ' + u.Name));
                body.appendChild(el('div', { class: 'sp-fieldlabel' }, 'Watched titles in their rows'));
                body.appendChild(ownSelect(v.querySelector('#spRowPlayed'), 'spUserPlayed', 'Same as everyone', s && s.RowPlayed, 'Watched titles for ' + u.Name));
                card.appendChild(body);
                userBox.appendChild(card);
                this.renderHideChips(card);
            });
            this.updateUserNotes();

            // holidays
            const hBox = v.querySelector('#spHolidays');
            hBox.textContent = '';
            (c.Holidays || []).forEach((h, i) => {
                const card = el('article', { class: 'sp-card sp-holiday', 'data-state': h.Enabled ? 'soon' : 'off', 'data-i': String(i) });
                const head = el('header');
                head.appendChild(el('span', { class: 'sp-emoji', 'aria-hidden': 'true' }, ICONS[h.Key] || '📅'));
                const name = el('div', { class: 'sp-grow' });
                name.appendChild(el('h3', {}, h.DisplayName));
                name.appendChild(el('div', { class: 'sp-status' }, ''));
                head.appendChild(name);
                const sw = switchBox('spHoliday', String(i), h.Enabled, h.DisplayName + ' row');
                head.appendChild(sw);
                card.appendChild(head);

                const body = el('div', { class: 'sp-body' });
                const facts = el('dl', { class: 'sp-facts' });
                const f1 = el('div'); f1.appendChild(el('dt', {}, 'Dates')); f1.appendChild(el('dd', { class: 'sp-dates' }, '...'));
                const f2 = el('div'); f2.appendChild(el('dt', {}, 'Titles tagged')); f2.appendChild(el('dd', { class: 'sp-tagged' }, '...'));
                facts.appendChild(f1); facts.appendChild(f2);
                body.appendChild(facts);
                body.appendChild(el('div', { class: 'sp-fieldlabel', style: 'margin-top:0' }, 'Home screen layout'));
                const layout = el('div', { class: 'sp-seg spLayout', 'data-i': String(i) });
                fillSeg(layout, [{ value: 'TwoRows', label: 'Two rows', icon: 'two' }, { value: 'OneRow', label: 'One row', icon: 'one' }], h.Layout === 'OneRow' ? 'OneRow' : 'TwoRows');
                body.appendChild(layout);
                body.appendChild(el('div', { class: 'sp-hint sp-layout-hint' }, ''));
                card.appendChild(body);
                hBox.appendChild(card);
            });
            this.updateHolidayCards();
        }

        // ---- status: stat tiles and holiday cards ----

        statusFor(key) {
            const list = (this.status && this.status.Holidays) || [];
            return list.filter((h) => h.Key === key)[0] || null;
        }

        updateHolidayCards() {
            const v = this.view;
            const today = this.status && this.status.Today ? parseDay(this.status.Today) : null;
            const dry = v.querySelector('#spDryRun').checked;
            Array.prototype.forEach.call(v.querySelectorAll('.sp-holiday'), (card) => {
                const h = this.config.Holidays[parseInt(card.getAttribute('data-i'), 10)];
                const on = card.querySelector('.spHoliday').checked;
                const s = this.statusFor(h.Key);
                let state = 'soon';
                let text = 'Waiting for the calendar';
                if (!on) { state = 'off'; text = 'Off'; }
                else if (s && today) {
                    const start = parseDay(s.Start);
                    const end = parseDay(s.End);
                    if (s.Active) { state = 'active'; text = (dry ? 'In season now' : 'Showing now') + ' until ' + fmtDay(end); }
                    else { text = 'Starts ' + inDays(daysBetween(today, start)); }
                }
                card.setAttribute('data-state', state);
                card.querySelector('.sp-status').textContent = text;
                card.querySelector('.sp-dates').textContent = s ? fmtDay(parseDay(s.Start)) + ' to ' + fmtDay(parseDay(s.End)) : '...';
                card.querySelector('.sp-tagged').textContent = s ? String(s.Tagged) : '...';
                card.querySelector('.sp-layout-hint').textContent = LAYOUT_HINT[card.querySelector('.spLayout').getAttribute('data-value')] || '';
            });
        }

        updateStats() {
            const v = this.view;
            const s = this.status || {};
            const l = s.LastScan || {};
            const holidays = s.Holidays || [];
            const enabled = {};
            (this.config.Holidays || []).forEach((h) => { enabled[h.Key] = h.Enabled; });
            const now = holidays.filter((h) => h.Active && enabled[h.Key]).map((h) => {
                const cfg = (this.config.Holidays || []).filter((x) => x.Key === h.Key)[0];
                return cfg ? cfg.DisplayName : h.Key;
            });
            v.querySelector('#spStatNow').textContent = now.length ? now.join(', ') : 'Nothing';
            v.querySelector('#spStatNowSub').textContent = now.length ? (s.DryRun ? 'Dry run: no rows are added yet' : 'Rows are on the home screen') : 'No holiday is in season today';
            const tagged = holidays.reduce((n, h) => n + (h.Tagged || 0), 0);
            v.querySelector('#spStatTagged').textContent = String(tagged);
            v.querySelector('#spStatTaggedSub').textContent = tagged === 0 && s.DryRun ? 'Dry run: nothing is tagged yet' : 'with a holiday tag from this plugin';
            v.querySelector('#spStatPending').textContent = String(s.Pending || 0);
            const badge = v.querySelector('#spReviewBadge');
            badge.textContent = String(s.Pending || 0);
            badge.hidden = !(s.Pending > 0);
            const never = !l.AtUtc || l.AtUtc.indexOf('0001') === 0;
            v.querySelector('#spStatScan').textContent = never ? 'Never' : (l.Running ? 'Scanning...' : new Date(l.AtUtc).toLocaleDateString(undefined, { month: 'short', day: 'numeric' }));
            v.querySelector('#spStatScanSub').textContent = never ? 'Use "Save and scan now"' : (l.DryRun ? 'Dry run: ' : '') + 'looked at ' + l.Scanned + ' titles';
            // review filter counts
            const counts = { Pending: s.Pending || 0, Approved: s.Approved || 0, Rejected: s.Rejected || 0, Auto: s.Auto || 0 };
            this.updateGuide();
            const names = { Pending: 'Waiting for review', Approved: 'Approved', Rejected: 'Rejected', Auto: 'Auto-tagged' };
            Array.prototype.forEach.call(v.querySelectorAll('#spReviewStatus button'), (b) => {
                const k = b.getAttribute('data-value');
                b.querySelector('.sp-seg-label').textContent = names[k] + ' (' + counts[k] + ')';
            });
        }

        // ---- save and scan ----

        collect() {
            const v = this.view;
            const c = this.config;
            c.DryRun = v.querySelector('#spDryRun').checked;
            c.TagPrefix = v.querySelector('#spTagPrefix').value || 'holiday-';
            c.RowPlacement = v.querySelector('#spRowPlace').value || 'End';
            c.RowsBefore = Math.max(1, Math.min(50, parseInt(v.querySelector('#spRowsBefore').value, 10) || 3));
            c.RowSortOrder = v.querySelector('#spRowSort').value || 'Random';
            c.RowPlayed = v.querySelector('#spRowPlayed').value || 'All';
            c.UnratedIsFamily = v.querySelector('#spUnrated').checked;
            c.ExcludeHorrorFromFamily = v.querySelector('#spHorror').checked;
            c.FamilyMaxRating = v.querySelector('#spFamilyRating').value || 'PG';
            c.UseTmdb = v.querySelector('#spUseTmdb').checked;
            const typed = v.querySelector('#spTmdbToken').value.trim();
            if (v.querySelector('#spTmdbClear').checked) { c.TmdbToken = ''; } else if (typed) { c.TmdbToken = typed; }
            c.IncludedLibraryIds = this.scannedIds();
            c.Users = [];
            Array.prototype.forEach.call(v.querySelectorAll('.spUserRow'), (card) => {
                if (!card.querySelector('.spUserOn').checked) { return; }
                const id = card.getAttribute('data-id');
                const user = this.users.filter((u) => u.Id === id)[0];
                // Only hides that still make sense are saved: the library must be scanned and open to this person.
                const valid = this.userLibraries(user).map((l) => String(l.ItemId));
                const hidden = Array.from(this.hidden[id] || []).filter((x) => valid.indexOf(x) >= 0); // saved as the libraries left out
                c.Users.push({ UserId: id, Content: card.querySelector('.spUserLevel').getAttribute('data-value'), HiddenLibraryIds: hidden, RowSortOrder: card.querySelector('.spUserSort').value || null, RowPlayed: card.querySelector('.spUserPlayed').value || null });
            });
            Array.prototype.forEach.call(v.querySelectorAll('.spHoliday'), (x) => {
                c.Holidays[parseInt(x.getAttribute('data-id'), 10)].Enabled = x.checked;
            });
            Array.prototype.forEach.call(v.querySelectorAll('.spLayout'), (x) => { c.Holidays[parseInt(x.getAttribute('data-i'), 10)].Layout = x.getAttribute('data-value'); });
            return c;
        }

        save(thenScan) {
            loading.show();
            ApiClient.updatePluginConfiguration(pluginId, this.collect()).then(() => {
                loading.hide();
                this.setDirty(false);
                this.updateTokenHintAfterSave();
                toast({ type: 'info', text: 'Settings saved.' });
                this.checkRows(); // apply the change now instead of at the next scheduled check
                if (thenScan) { this.startScan(); } else { this.refreshStatus(); }
            }).catch(() => {
                loading.hide();
                toast({ type: 'error', text: 'The settings were not saved.' });
            });
        }

        // After a save the token field is empty again and the saved flag follows what was just stored.
        updateTokenHintAfterSave() {
            const v = this.view;
            v.querySelector('#spTmdbToken').value = '';
            v.querySelector('#spTmdbClear').checked = false;
            this.updateTokenHint();
        }

        // Shows what the last row check did, so it is clear whether the rows were added, moved or skipped, and why.
        showRowCheck(c) {
            const out = this.view.querySelector('#spRowCheckOut');
            if (!c || !c.AtUtc || c.AtUtc.indexOf('0001') === 0) { return; }
            out.textContent = 'Last check ' + new Date(c.AtUtc).toLocaleString() + (c.DryRun ? ' (dry run: nothing was changed)' : '') + ':\n' + (c.Lines || []).join('\n');
            out.style.whiteSpace = 'pre-wrap';
        }

        checkRows() {
            const btn = this.view.querySelector('#spRowCheck');
            btn.disabled = true;
            ApiClient.ajax({ type: 'POST', url: ApiClient.getUrl('SeasonalPass/CheckRows'), dataType: 'json' }).then((r) => {
                btn.disabled = false;
                this.showRowCheck(r);
            }).catch(() => {
                btn.disabled = false;
                toast({ type: 'error', text: 'The row check could not run.' });
            });
        }

        startScan() {
            ApiClient.ajax({ type: 'POST', url: ApiClient.getUrl('SeasonalPass/Scan'), dataType: 'json' }).then(() => {
                this.refreshStatus();
            });
        }

        refreshStatus() {
            return ApiClient.getJSON(ApiClient.getUrl('SeasonalPass/Status')).then((s) => {
                this.status = s;
                const l = s.LastScan || {};
                const box = this.view.querySelector('#spScanStatus');
                const samples = this.view.querySelector('#spScanSamples');
                this.updateStats();
                this.showRowCheck(s.LastRowCheck);
                this.updateHolidayCards();
                if (!l.AtUtc || l.AtUtc.indexOf('0001') === 0) { box.textContent = 'No scan yet.'; samples.textContent = ''; return; }
                const when = new Date(l.AtUtc).toLocaleString();
                box.textContent = (l.Running ? 'Scanning... ' : '') + when + (l.DryRun ? ' (dry run: nothing was changed)' : '') +
                    ': looked at ' + l.Scanned + ', tags to add ' + l.TagsAdded + ', to remove ' + l.TagsRemoved +
                    ', waiting for review ' + (s.Pending || 0) + (l.Warning ? '. ' + l.Warning : '') + (l.Error ? '. Error: ' + l.Error : '');
                samples.textContent = (l.Samples || []).join('\n');
                if (l.Running) { this.pollTimer = setTimeout(() => this.refreshStatus(), 2000); }
            });
        }

        // ---- review ----

        fillReviewHolidays() {
            const sel = this.view.querySelector('#spReviewHoliday');
            const keep = sel.value;
            sel.textContent = '';
            sel.appendChild(el('option', { value: '' }, 'All holidays'));
            (this.config.Holidays || []).forEach((h) => sel.appendChild(el('option', { value: h.Key }, h.DisplayName)));
            sel.value = keep || '';
        }

        reviewKey(e) { return e.ItemId + ':' + e.Holiday; }

        // Loads the whole list for the chosen filters (the server sends at most REVIEW_FETCH at a time),
        // so titles can be grouped by series and picked across pages.
        // keepPlace: reload but leave every title and series where it was on the list (used by Undo).
        loadReview(keepPlace) {
            const v = this.view;
            const status = v.querySelector('#spReviewStatus').getAttribute('data-value');
            const holiday = v.querySelector('#spReviewHoliday').value;
            const ticket = (this.reviewTicket = (this.reviewTicket || 0) + 1);
            const all = [];
            const step = (skip) => {
                const params = { Status: status, Skip: skip, Take: REVIEW_FETCH };
                if (holiday) { params.Holiday = holiday; }
                return ApiClient.getJSON(ApiClient.getUrl('SeasonalPass/Review', params)).then((r) => {
                    const items = r.Items || [];
                    items.forEach((e) => all.push(e));
                    return items.length > 0 && all.length < r.Total ? step(all.length) : null;
                });
            };
            return step(0).then(() => {
                if (ticket !== this.reviewTicket) { return; } // a newer request replaced this one
                // Movies and TV episodes can be looked at separately; the filter is applied here, to what the server sent
                const type = v.querySelector('#spReviewType').value;
                this.review = { status: status, all: type ? all.filter((e) => e.Type === type) : all };
                this.holidayCache = {}; // decisions and tags may have changed: ask again for what is on screen
                if (!keepPlace) { this.reviewPage = 0; this.sel = new Set(); }
                this.freezeOrder(!!keepPlace);
                this.renderReview();
            });
        }

        // The list is ordered by score once, when it is loaded, and then each title or series keeps its place until it is
        // completely dealt with. Without this a series sinks down the list as soon as its best episode is decided.
        freezeOrder(keep) {
            if (!keep || !this.reviewRank) { this.reviewRank = {}; }
            const rank = this.reviewRank;
            let next = 0;
            Object.keys(rank).forEach((k) => { next = Math.max(next, rank[k] + 1); });
            if (!keep || !this.groupStart) { this.groupStart = {}; }
            this.reviewUnits().forEach((u) => {
                if (!Object.prototype.hasOwnProperty.call(rank, u.id)) { rank[u.id] = next++; }
                // how many episodes a series started with: whether it opens by itself must not flip as episodes are decided
                if (u.kind === 'group' && !Object.prototype.hasOwnProperty.call(this.groupStart, u.key)) { this.groupStart[u.key] = u.items.length; }
            });
        }

        // Episodes of the same series (and holiday) form one group; everything else is a single row. Best score first.
        reviewUnits() {
            const groups = {};
            const units = [];
            this.review.all.forEach((e) => {
                if (!e.SeriesName) { units.push({ kind: 'single', id: 's:' + this.reviewKey(e), items: [e], score: e.Score }); return; }
                const k = e.SeriesName + '\u0001' + e.Holiday;
                if (!groups[k]) { groups[k] = { kind: 'group', id: 'g:' + k, key: k, name: e.SeriesName, holiday: e.Holiday, items: [] }; }
                groups[k].items.push(e);
            });
            Object.keys(groups).forEach((k) => {
                const g = groups[k];
                g.score = Math.max.apply(null, g.items.map((e) => e.Score));
                // a series down to its last episode becomes a plain row but keeps the series' id, so it keeps its place
                units.push(g.items.length === 1 ? { kind: 'single', id: g.id, items: g.items, score: g.score } : g);
            });
            const rank = this.reviewRank || {};
            const at = (u) => (Object.prototype.hasOwnProperty.call(rank, u.id) ? rank[u.id] : Infinity);
            units.sort((a, b) => (at(a) === at(b) ? 0 : at(a) < at(b) ? -1 : 1) || b.score - a.score || (a.items[0].Name < b.items[0].Name ? -1 : 1));
            return units;
        }

        groupIsOpen(g) {
            if (Object.prototype.hasOwnProperty.call(this.groupOpen, g.key)) { return this.groupOpen[g.key]; }
            if (this.groupAll !== null) { return this.groupAll; }
            const started = this.groupStart && Object.prototype.hasOwnProperty.call(this.groupStart, g.key) ? this.groupStart[g.key] : g.items.length;
            return started <= 4;
        }

        reviewRow(e, holidayNames, inGroup) {
            const key = this.reviewKey(e);
            const entry = el('div', { class: 'sp-review-entry', 'data-key': key, 'data-id': String(e.ItemId), 'data-open': 'false' });
            entry._e = e;
            const row = el('label', { class: 'sp-review-item', 'data-key': key });
            row.appendChild(el('input', { type: 'checkbox', class: 'spReviewPick', 'data-id': key }));
            const main = el('div', { class: 'sp-review-main' });
            const title = el('div', { class: 'sp-review-title' }, e.Name);
            title.appendChild(el('span', { class: 'sp-pill' }, String(e.Type || '').toLowerCase()));
            main.appendChild(title);
            if (e.SeriesName && !inGroup) { main.appendChild(el('div', { class: 'sp-review-series' }, e.SeriesName)); }
            // always name the holiday: the same episode can be a candidate for more than one, in separate groups
            main.appendChild(el('div', { class: 'sp-review-reasons' }, 'Why ' + (holidayNames[e.Holiday] || e.Holiday) + ': ' + ((e.Reasons || []).join(', ') || 'no evidence recorded')));
            row.appendChild(main);
            const meta = el('div', { class: 'sp-review-meta' });
            meta.appendChild(el('span', { class: 'sp-pill sp-pill-holiday' }, holidayNames[e.Holiday] || e.Holiday));
            const pct = Math.round(e.Score * 100);
            const meter = el('div', { class: 'sp-meter', title: pct + '% sure' });
            meter.appendChild(el('i', { style: 'width:' + Math.max(4, Math.min(100, pct)) + '%' }));
            meta.appendChild(meter);
            meta.appendChild(el('span', {}, pct + '% sure'));
            row.appendChild(meta);
            const btns = el('div', { class: 'sp-rowbtns' });
            btns.appendChild(el('button', { type: 'button', class: 'sp-linkbtn spRowMore', 'aria-expanded': 'false', 'aria-label': 'Show details for ' + e.Name }, 'Details'));
            const st = this.review.status;
            // In the Approved list there is nothing to approve, and in the Rejected list nothing to reject; either can go back to review.
            if (st !== 'Pending' && st !== 'Auto') { btns.appendChild(el('button', { type: 'button', class: 'sp-linkbtn spRowBack', 'data-key': key, title: 'Put back in the waiting list and look at it again', 'aria-label': 'Put ' + e.Name + ' back in review' }, 'Put back in review')); }
            if (st !== 'Rejected') { btns.appendChild(el('button', { type: 'button', class: 'sp-rowbtn sp-no spRowNo', 'data-key': key, title: st === 'Auto' ? 'Remove this tag' : 'Reject', 'aria-label': (st === 'Auto' ? 'Remove the tag from ' : 'Reject ') + e.Name }, '✕')); }
            if (st !== 'Approved') { btns.appendChild(el('button', { type: 'button', class: 'sp-rowbtn sp-ok spRowOk', 'data-key': key, title: st === 'Auto' ? 'Keep this tag' : 'Approve', 'aria-label': (st === 'Auto' ? 'Keep the tag on ' : 'Approve ') + e.Name }, '✓')); }
            row.appendChild(btns);
            entry.appendChild(row);
            entry.appendChild(el('div', { class: 'sp-detail' }));
            return entry;
        }

        isExpanded(key) { return this.expandAll || this.expanded.has(key); }

        // Opens or closes every row's detail panel to match the chosen state, then loads what is missing.
        applyExpansion() {
            const v = this.view;
            Array.prototype.forEach.call(v.querySelectorAll('.sp-review-entry'), (en) => {
                const open = this.isExpanded(en.getAttribute('data-key'));
                en.setAttribute('data-open', String(open));
                const b = en.querySelector('.spRowMore');
                b.textContent = open ? 'Hide details' : 'Details';
                b.setAttribute('aria-expanded', String(open));
                b.setAttribute('aria-label', (open ? 'Hide' : 'Show') + ' details for ' + en._e.Name);
            });
            const all = v.querySelector('#spReviewMore');
            all.textContent = this.expandAll ? 'Collapse all details' : 'Expand all details';
            all.setAttribute('aria-pressed', String(this.expandAll));
            this.ensureDetails();
        }

        // Asks Emby for the overview, air date and picture of every open row that is on screen and not yet known.
        ensureDetails() {
            const v = this.view;
            const need = [];
            Array.prototype.forEach.call(v.querySelectorAll('.sp-review-entry[data-open="true"]'), (en) => {
                if (en.closest('.sp-group[data-open="false"]')) { return; } // rows of a closed series wait until it is opened
                const id = en.getAttribute('data-id');
                if (!Object.prototype.hasOwnProperty.call(this.detailCache, id) && !this.detailPending[id] && need.indexOf(id) < 0) { need.push(id); }
            });
            this.fillDetails();
            this.ensureHolidays();
            for (let i = 0; i < need.length; i += 40) {
                const batch = need.slice(i, i + 40);
                batch.forEach((id) => { this.detailPending[id] = true; });
                const url = ApiClient.getUrl('Users/' + ApiClient.getCurrentUserId() + '/Items', {
                    Ids: batch.join(','), Fields: 'Overview,PremiereDate,ProductionYear', EnableImageTypes: 'Primary', Limit: batch.length
                });
                ApiClient.getJSON(url).then((r) => {
                    const byId = {};
                    ((r && r.Items) || []).forEach((it) => { byId[String(it.Id)] = it; });
                    batch.forEach((id) => { this.detailCache[id] = byId[id] || null; delete this.detailPending[id]; });
                    this.detailFailed = false;
                    this.fillDetails();
                }).catch((err) => {
                    console.error('Seasonal Pass: details could not be loaded', err);
                    batch.forEach((id) => { delete this.detailPending[id]; });
                    this.detailFailed = true;
                    this.fillDetails();
                });
            }
        }

        // Fetches the holiday tags of every open row on screen that is not known yet (separate from Emby's details,
        // so a failure here never hides the overview and picture).
        ensureHolidays() {
            const need = [];
            Array.prototype.forEach.call(this.view.querySelectorAll('.sp-review-entry[data-open="true"]'), (en) => {
                if (en.closest('.sp-group[data-open="false"]')) { return; }
                const id = en.getAttribute('data-id');
                if (!Object.prototype.hasOwnProperty.call(this.holidayCache, id) && !this.holidayPending[id] && need.indexOf(id) < 0) { need.push(id); }
            });
            for (let i = 0; i < need.length; i += 40) {
                const batch = need.slice(i, i + 40);
                batch.forEach((id) => { this.holidayPending[id] = true; });
                const ticket = this.reviewTicket;
                ApiClient.getJSON(ApiClient.getUrl('SeasonalPass/Review/Holidays', { Ids: batch.join(',') })).then((r) => {
                    batch.forEach((id) => { delete this.holidayPending[id]; });
                    if (ticket !== this.reviewTicket) { return; } // the list was reloaded meanwhile; ask again for what is on screen
                    batch.forEach((id) => { this.holidayCache[id] = (r && r[id]) || null; });
                    this.holidayFailed = false;
                    this.fillHolidays();
                }).catch((err) => {
                    console.error('Seasonal Pass: holiday tags could not be loaded', err);
                    batch.forEach((id) => { delete this.holidayPending[id]; });
                    this.holidayFailed = true;
                    this.fillHolidays();
                });
            }
        }

        // Holidays you can move a title to: the enabled ones the rules know.
        moveHolidays() {
            return (this.config.Holidays || []).filter((h) => KNOWN_HOLIDAYS.indexOf(h.Key) >= 0 && h.Enabled !== false);
        }

        fillMoveSelect() {
            const sel = this.view.querySelector('#spReviewMoveTo');
            sel.textContent = '';
            this.moveHolidays().forEach((h) => sel.appendChild(el('option', { value: h.Key }, 'Move to ' + h.DisplayName)));
            this.view.querySelector('#spReviewMove').disabled = sel.options.length === 0;
        }

        holidayStateText(h) {
            const pct = Math.round((h.Score || 0) * 100) + '% sure';
            switch (h.State) {
                case 'Rejected': return 'Rejected by you. ' + (h.HasTag ? (h.Ours ? 'The tag comes off.' : 'A tag added by hand stays.') : 'Not tagged.');
                case 'Approved': return 'Approved by you. ' + (h.HasTag ? 'Tagged.' : 'The tag is added when the title is re-scanned.');
                case 'Manual': return 'Tagged by hand. Seasonal Pass leaves it alone.';
                case 'Tagged': return 'Tagged: a sure match (' + pct + ').';
                case 'WillBeTagged': return 'A sure match (' + pct + '). The tag is added at the next scan.';
                case 'Waiting': return 'Waiting for your review (' + pct + ').';
                case 'Outdated': return 'Still in the waiting list from an older scan, but with the current rules it is no longer a maybe. Re-scan clears it.';
                default: return 'No match. Not tagged.';
            }
        }

        // Fills the "holiday tags on this title" block of every open row from the cache.
        fillHolidays() {
            const names = {};
            (this.config.Holidays || []).forEach((h) => { names[h.Key] = h.DisplayName; });
            Array.prototype.forEach.call(this.view.querySelectorAll('.sp-hol'), (box) => {
                const en = box.closest('.sp-review-entry');
                const id = en.getAttribute('data-id');
                const e = en._e;
                const known = Object.prototype.hasOwnProperty.call(this.holidayCache, id);
                const list = known ? this.holidayCache[id] : undefined;
                const state = known ? (list ? 'ready' : 'gone') : (this.holidayFailed && !this.holidayPending[id] ? 'failed' : 'loading');
                if (box.getAttribute('data-state') === state && state !== 'ready' && state !== 'loading') { return; }
                box.setAttribute('data-state', state);
                box.textContent = '';
                if (state === 'gone') { box.hidden = true; return; }
                box.hidden = false;
                box.appendChild(el('div', { class: 'sp-hol-head' }, 'Holiday tags on this title'));
                if (state === 'ready') { box.appendChild(el('div', { class: 'sp-sub sp-hol-note' }, 'Each holiday is decided on its own: rejecting or approving one never changes the others.')); }
                if (state === 'loading') { box.appendChild(el('div', { class: 'sp-sub' }, 'Loading...')); return; }
                if (state === 'failed') { box.appendChild(el('div', { class: 'sp-sub' }, 'The holiday tags could not be loaded.')); return; }
                list.forEach((h) => {
                    const row = el('div', { class: 'sp-hol-row', 'data-holiday': h.Key, 'data-state': h.State, 'data-this': String(h.Key === e.Holiday) });
                    row.appendChild(el('span', { class: 'sp-hol-name' }, names[h.Key] || h.Key));
                    row.appendChild(el('span', { class: 'sp-hol-state', title: (h.Reasons || []).join(', ') }, this.holidayStateText(h)));
                    const label = names[h.Key] || h.Key;
                    const act = (cls, text, aria) => row.appendChild(el('button', { type: 'button', class: 'sp-linkbtn ' + cls, 'data-id': id, 'data-holiday': h.Key, 'aria-label': aria + ' ' + label + ' for ' + e.Name }, text));
                    if (['Tagged', 'WillBeTagged', 'Waiting', 'Approved'].indexOf(h.State) >= 0) { act('spHolNo', "Don't tag", "Don't tag as"); }
                    if (['Waiting', 'NoMatch', 'Rejected'].indexOf(h.State) >= 0) { act('spHolOk', 'Tag it', 'Tag as'); }
                    if (['Approved', 'Rejected'].indexOf(h.State) >= 0) { act('spHolBack', 'Put back in review', 'Put back in review:'); }
                    if (h.State === 'Outdated') { row.appendChild(el('button', { type: 'button', class: 'sp-linkbtn spRescanOne', 'data-key': id + ':' + h.Key, 'aria-label': 'Re-scan ' + e.Name }, 'Re-scan this title')); }
                    box.appendChild(row);
                });
                const others = this.moveHolidays().filter((h) => h.Key !== e.Holiday);
                if (others.length > 0) {
                    const mv = el('div', { class: 'sp-hol-move' });
                    mv.appendChild(el('span', { class: 'sp-sub' }, 'Wrong holiday? Take it off ' + (names[e.Holiday] || e.Holiday) + ' and put it under'));
                    const sel = el('select', { class: 'sp-input', 'aria-label': 'Holiday to move ' + e.Name + ' to' });
                    others.forEach((h) => sel.appendChild(el('option', { value: h.Key }, h.DisplayName)));
                    // suggest the holiday this title already fits best, if there is one
                    const fit = list.filter((h) => h.Key !== e.Holiday && ['Tagged', 'WillBeTagged', 'Approved'].indexOf(h.State) >= 0 && others.some((o) => o.Key === h.Key))[0];
                    if (fit) { sel.value = fit.Key; }
                    mv.appendChild(sel);
                    mv.appendChild(el('button', { type: 'button', class: 'sp-btn spMoveOne', 'data-key': this.reviewKey(e) }, 'Move'));
                    box.appendChild(mv);
                }
            });
        }

        tagSummary(r) {
            let t = '';
            if (r && (r.TagsAdded || r.TagsRemoved)) { t += ' Tags ' + (r.DryRun ? 'that would change' : 'changed') + ': ' + r.TagsAdded + ' added, ' + r.TagsRemoved + ' removed.'; }
            if (r && r.DryRun) { t += ' (Dry run: no tags were changed.)'; }
            return t;
        }

        // One holiday of one title, from its details panel: do not tag it, tag it, or put the decision back.
        holidayAction(id, holiday, kind) {
            const key = id + ':' + holiday;
            const name = (this.config.Holidays || []).filter((h) => h.Key === holiday).map((h) => h.DisplayName)[0] || holiday;
            this.hideUndo();
            const rescan = () => this.post({ Items: [key], Reset: kind === 'back' }, 'SeasonalPass/Review/Rescan');
            const first = kind === 'back' ? Promise.resolve() : this.post({ Items: [key], Approve: kind === 'ok' });
            return first.then(rescan).then((r) => {
                const said = kind === 'no' ? 'Will not tag it as ' + name + '.' : kind === 'ok' ? 'Tagging it as ' + name + '.' : 'Put back in review for ' + name + '.';
                toast({ type: 'info', text: r.Busy ? said + ' A full scan is running, so the tag changes after it.' : said + this.tagSummary(r) });
                this.afterHolidayChange([id]);
            }).catch(() => toast({ type: 'error', text: 'The change was not saved.' }));
        }

        afterHolidayChange(ids) {
            ids.forEach((id) => { delete this.holidayCache[id]; });
            this.sel = new Set();
            this.loadReview(true);
            this.refreshStatus();
        }

        // Takes the chosen titles off the holiday they are listed under and puts them under another one.
        moveHoliday(keys, to) {
            if (!keys || keys.length === 0) { toast({ type: 'info', text: 'Pick at least one title first.' }); return Promise.resolve(); }
            if (!to) { toast({ type: 'info', text: 'Pick the holiday to move them to.' }); return Promise.resolve(); }
            const from = keys.filter((k) => k.split(':')[1] !== to);
            if (from.length === 0) { toast({ type: 'info', text: 'They are already under that holiday.' }); return Promise.resolve(); }
            const ids = [];
            from.forEach((k) => { const id = k.split(':')[0]; if (ids.indexOf(id) < 0) { ids.push(id); } });
            const target = ids.map((id) => id + ':' + to);
            const name = (this.config.Holidays || []).filter((h) => h.Key === to).map((h) => h.DisplayName)[0] || to;
            this.hideUndo();
            return this.post({ Items: from, Approve: false })
                .then(() => this.post({ Items: target, Approve: true }))
                .then(() => this.post({ Items: target, Reset: false }, 'SeasonalPass/Review/Rescan'))
                .then((r) => {
                    const said = 'Moved ' + ids.length + (ids.length === 1 ? ' title' : ' titles') + ' to ' + name + '.';
                    toast({ type: 'info', text: r.Busy ? said + ' A full scan is running, so the tags change after it.' : said + this.tagSummary(r) });
                    this.afterHolidayChange(ids);
                }).catch(() => toast({ type: 'error', text: 'The titles could not be moved.' }));
        }

        fillDetails() {
            Array.prototype.forEach.call(this.view.querySelectorAll('.sp-review-entry[data-open="true"]'), (en) => {
                const id = en.getAttribute('data-id');
                const box = en.querySelector('.sp-detail');
                const known = Object.prototype.hasOwnProperty.call(this.detailCache, id);
                const state = known ? (this.detailCache[id] ? 'ready' : 'gone') : (this.detailFailed && !this.detailPending[id] ? 'failed' : 'loading');
                if (box.getAttribute('data-state') === state && state !== 'loading') { return; }
                box.setAttribute('data-state', state);
                box.textContent = '';
                if (state === 'loading') { box.appendChild(el('div', { class: 'sp-sub' }, 'Loading details...')); return; }
                if (state === 'failed') { box.appendChild(el('div', { class: 'sp-sub' }, 'The details could not be loaded from Emby. Close and open this row to try again.')); return; }
                if (state === 'gone') { box.appendChild(el('div', { class: 'sp-sub' }, 'Emby no longer has this title, so there is nothing more to show.')); return; }
                this.buildDetail(box, this.detailCache[id], en._e);
            });
            this.fillHolidays();
        }

        buildDetail(box, it, e) {
            const terms = matchedTerms(e.Reasons);
            const tag = it.ImageTags && it.ImageTags.Primary;
            if (tag) {
                const img = el('img', { class: 'sp-thumb', alt: '', loading: 'lazy',
                    src: ApiClient.getUrl('Items/' + it.Id + '/Images/Primary', { maxWidth: 480, quality: 80, tag: tag }) });
                box.appendChild(img);
            } else {
                box.appendChild(el('div', { class: 'sp-thumb sp-thumb-none' }, 'No picture'));
            }
            const text = el('div', { class: 'sp-detail-text' });
            const facts = [];
            if (e.SeriesName) { facts.push(e.SeriesName); }
            if (it.ParentIndexNumber != null && it.IndexNumber != null) { facts.push('Season ' + it.ParentIndexNumber + ', episode ' + it.IndexNumber); }
            if (it.PremiereDate) {
                const d = new Date(it.PremiereDate);
                facts.push('Aired ' + (isNaN(d) ? it.PremiereDate : d.toLocaleDateString(undefined, { year: 'numeric', month: 'short', day: 'numeric', timeZone: 'UTC' })));
            } else { facts.push(e.Type === 'Episode' ? 'Air date unknown' : (it.ProductionYear ? 'Year ' + it.ProductionYear : 'No date')); }
            text.appendChild(el('div', { class: 'sp-detail-facts' }, facts.join(' · ')));
            const ov = el('p', { class: 'sp-detail-overview' });
            if (it.Overview) { ov.appendChild(highlighted(it.Overview, terms)); } else { ov.className += ' sp-sub'; ov.textContent = 'Emby has no overview for this title.'; }
            text.appendChild(ov);
            const link = el('a', { class: 'sp-detail-link', target: '_blank', rel: 'noopener',
                href: location.pathname + '#!/item?id=' + encodeURIComponent(it.Id) + '&serverId=' + encodeURIComponent(ApiClient.serverId ? ApiClient.serverId() : (it.ServerId || '')) }, 'Open in Emby');
            text.appendChild(link);
            text.appendChild(el('button', { type: 'button', class: 'sp-linkbtn spRescanOne', 'data-key': this.reviewKey(e), title: 'Look at this title again with the current rules' }, 'Re-scan this title'));
            text.appendChild(el('div', { class: 'sp-hol', 'data-state': '' }));
            box.appendChild(text);
        }

        renderReview() {
            const v = this.view;
            const box = v.querySelector('#spReviewList');
            const status = this.review.status;
            const units = this.reviewUnits();
            const pages = Math.max(1, Math.ceil(units.length / REVIEW_UNITS));
            if (this.reviewPage >= pages) { this.reviewPage = pages - 1; }
            const shown = units.slice(this.reviewPage * REVIEW_UNITS, (this.reviewPage + 1) * REVIEW_UNITS);
            this.reviewPageKeys = [];
            const holidayNames = {};
            (this.config.Holidays || []).forEach((h) => { holidayNames[h.Key] = h.DisplayName; });

            box.textContent = '';
            shown.forEach((u) => {
                if (u.kind === 'single') {
                    this.reviewPageKeys.push(this.reviewKey(u.items[0]));
                    box.appendChild(this.reviewRow(u.items[0], holidayNames, false));
                    return;
                }
                const open = this.groupIsOpen(u);
                const keys = u.items.map((e) => this.reviewKey(e));
                keys.forEach((k) => this.reviewPageKeys.push(k));
                const g = el('div', { class: 'sp-group', 'data-open': String(open), 'data-gkey': u.key });
                const head = el('div', { class: 'sp-group-head' });
                head.appendChild(el('input', { type: 'checkbox', class: 'spGroupPick', 'aria-label': 'Select every episode of ' + u.name }));
                const tog = el('button', { type: 'button', class: 'sp-group-toggle spGroupToggle', 'aria-expanded': String(open) });
                tog.appendChild(el('span', { class: 'sp-caret', 'aria-hidden': 'true' }, '▸'));
                tog.appendChild(document.createTextNode(u.name + ' · ' + u.items.length + ' episodes'));
                tog.appendChild(el('span', { class: 'sp-pill' }, holidayNames[u.holiday] || u.holiday));
                head.appendChild(tog);
                const lo = Math.round(Math.min.apply(null, u.items.map((e) => e.Score)) * 100);
                const hi = Math.round(u.score * 100);
                head.appendChild(el('span', { class: 'sp-sub' }, (lo === hi ? lo : lo + '-' + hi) + '% sure'));
                const btns = el('div', { class: 'sp-rowbtns' });
                if (status !== 'Pending' && status !== 'Auto') { btns.appendChild(el('button', { type: 'button', class: 'sp-btn spGroupBack', title: 'Put all ' + u.items.length + ' episodes back in the waiting list' }, 'Put back in review')); }
                if (status !== 'Rejected') { btns.appendChild(el('button', { type: 'button', class: 'sp-btn spGroupNo', title: 'Reject all ' + u.items.length + ' episodes' }, 'Reject all')); }
                if (status !== 'Approved') { btns.appendChild(el('button', { type: 'button', class: 'sp-btn sp-primary spGroupOk', title: 'Approve all ' + u.items.length + ' episodes' }, 'Approve all')); }
                head.appendChild(btns);
                g.appendChild(head);
                const body = el('div', { class: 'sp-group-body' });
                u.items.forEach((e) => body.appendChild(this.reviewRow(e, holidayNames, true)));
                g.appendChild(body);
                g._keys = keys;
                box.appendChild(g);
            });
            if (units.length === 0) {
                const empty = el('div', { class: 'sp-empty' });
                empty.appendChild(el('span', { class: 'sp-emoji', 'aria-hidden': 'true' }, status === 'Pending' ? '✅' : '📭'));
                empty.appendChild(el('div', {}, status === 'Pending' ? 'Nothing is waiting for review.' : status === 'Auto' ? 'Nothing has been tagged automatically yet. (A dry run changes no tags, so it lists nothing.)' : 'Nothing here yet.'));
                box.appendChild(empty);
            }

            const total = this.review.all.length;
            const info = total === 0 ? '' : 'Page ' + (this.reviewPage + 1) + ' of ' + pages + ' · ' + total + (total === 1 ? ' title' : ' titles');
            Array.prototype.forEach.call(v.querySelectorAll('.spInfo'), (x) => { x.textContent = info; });
            Array.prototype.forEach.call(v.querySelectorAll('.spPrev'), (x) => { x.disabled = this.reviewPage === 0; });
            Array.prototype.forEach.call(v.querySelectorAll('.spNext'), (x) => { x.disabled = this.reviewPage >= pages - 1; });
            const hasGroups = units.some((u) => u.kind === 'group');
            const gb = v.querySelector('#spReviewGroups');
            gb.hidden = !hasGroups;
            gb.textContent = this.groupAll === true ? 'Close all series' : 'Open all series';
            box.setAttribute('data-evidence', this.evidenceShown ? 'show' : 'hide');
            this.applyExpansion();
            this.updateSelection();
        }

        // Keeps every checkbox, the top bar and the group boxes in step with the chosen set.
        updateSelection() {
            const v = this.view;
            const n = this.sel.size;
            const total = this.review ? this.review.all.length : 0;
            Array.prototype.forEach.call(v.querySelectorAll('.spReviewPick'), (x) => { x.checked = this.sel.has(x.getAttribute('data-id')); });
            Array.prototype.forEach.call(v.querySelectorAll('.sp-group'), (g) => {
                const on = g._keys.filter((k) => this.sel.has(k)).length;
                const box = g.querySelector('.spGroupPick');
                box.checked = on === g._keys.length;
                box.indeterminate = on > 0 && on < g._keys.length;
            });
            const pageKeys = this.reviewPageKeys || [];
            const onPage = pageKeys.filter((k) => this.sel.has(k)).length;
            const all = v.querySelector('#spReviewAll');
            all.checked = pageKeys.length > 0 && onPage === pageKeys.length;
            all.indeterminate = onPage > 0 && onPage < pageKeys.length;
            all.disabled = pageKeys.length === 0;
            const bar = v.querySelector('#spReviewBar');
            bar.setAttribute('data-selected', String(n));
            v.querySelector('#spReviewBarText').textContent = n === 0 ? 'Select this page' : n + (n === 1 ? ' title selected' : ' titles selected');
            const more = v.querySelector('#spReviewSelectAll');
            more.hidden = !(n > 0 && n < total);
            more.textContent = 'Select all ' + total;
            v.querySelector('#spReviewPick').disabled = total === 0;
            v.querySelector('#spReviewBack').hidden = !this.review || this.review.status === 'Pending' || this.review.status === 'Auto';
        }

        toggleKeys(keys, on) {
            keys.forEach((k) => { if (on) { this.sel.add(k); } else { this.sel.delete(k); } });
            this.updateSelection();
        }

        // Sends a decision for the given titles, takes them off the list at once and offers Undo.
        decide(keys, approve) {
            if (!keys || keys.length === 0) { toast({ type: 'info', text: 'Pick at least one title first.' }); return; }
            const before = this.review.status;
            if (before === 'Auto') { return this.decideAuto(keys, approve); }
            const entries = this.review.all.filter((e) => keys.indexOf(this.reviewKey(e)) >= 0);
            this.post({ Items: keys, Approve: approve }).then((r) => {
                const gone = new Set(keys);
                this.review.all = this.review.all.filter((e) => !gone.has(this.reviewKey(e)));
                keys.forEach((k) => this.sel.delete(k));
                this.renderReview();
                this.refreshStatus();
                this.showUndo((approve ? 'Approved ' : 'Rejected ') + r.Updated + (r.Updated === 1 ? ' title' : ' titles') + '. Tags change on the next scan.', keys, before, entries);
            }).catch(() => toast({ type: 'error', text: 'The choice was not saved.' }));
        }

        // Spot-checking the automatic tags: rejecting takes the tag off straight away (a re-scan applies it); approving keeps it
        // for good and moves the title to the Approved list, where Put back in review undoes it.
        decideAuto(keys, approve) {
            this.hideUndo();
            const n = keys.length;
            const plural = n + (n === 1 ? ' tag' : ' tags');
            return this.post({ Items: keys, Approve: approve })
                .then(() => (approve ? null : this.post({ Items: keys, Reset: false }, 'SeasonalPass/Review/Rescan')))
                .then((r) => {
                    const text = approve
                        ? 'Kept ' + plural + '. They are now in the Approved list and stay even if the rules change. Put back in review undoes it.'
                        : (r && r.Busy ? 'Rejected ' + plural + '. A full scan is running, so the tags come off after it.' : 'Rejected ' + plural + '; never tagged again.' + this.tagSummary(r));
                    toast({ type: 'info', text: text });
                    this.sel = new Set();
                    this.loadReview(true);
                    this.refreshStatus();
                }).catch(() => toast({ type: 'error', text: 'The choice was not saved.' }));
        }

        post(body, path) {
            loading.show();
            return ApiClient.ajax({
                type: 'POST', url: ApiClient.getUrl(path || 'SeasonalPass/Review/Decide'), dataType: 'json',
                contentType: 'application/json', data: JSON.stringify(body)
            }).then((r) => { loading.hide(); return r; }, (e) => { loading.hide(); throw e; });
        }

        // Looks at the chosen titles again with the current rules. With reset, any approve or reject is cleared first,
        // so a title that is still a maybe goes back to the waiting list.
        rescan(keys, reset) {
            if (!keys || keys.length === 0) { toast({ type: 'info', text: 'Pick at least one title first.' }); return Promise.resolve(); }
            this.hideUndo();
            const plural = (n) => n + (n === 1 ? ' title' : ' titles');
            return this.post({ Items: keys, Reset: !!reset }, 'SeasonalPass/Review/Rescan').then((r) => {
                if (r.Busy) { toast({ type: 'info', text: 'A full scan is running right now. Try again in a minute.' }); return; }
                const settled = r.Requested - r.Waiting;
                let text;
                if (reset) {
                    text = r.Waiting + ' back in the waiting list' + (settled > 0 ? ', ' + settled + ' settled by the rules instead (it is now a clear match, or no longer matches)' : '') + '.';
                } else {
                    text = 'Looked at ' + plural(r.Scanned) + ' again: ' + r.Waiting + ' waiting for review' + (settled > 0 ? ', ' + settled + ' settled by the rules' : '') + '.';
                }
                if (r.TagsAdded || r.TagsRemoved) { text += ' Tags ' + (r.DryRun ? 'that would change' : 'changed') + ': ' + r.TagsAdded + ' added, ' + r.TagsRemoved + ' removed.'; }
                if (r.DryRun) { text += ' (Dry run: no tags were changed.)'; }
                toast({ type: 'info', text: text });
                this.sel = new Set();
                this.loadReview(true);
                this.refreshStatus();
            }).catch(() => toast({ type: 'error', text: 'The title could not be looked at again.' }));
        }

        showUndo(text, keys, previousStatus) {
            const v = this.view;
            if (this.undoTimer) { clearTimeout(this.undoTimer); }
            this.undo = { keys: keys, status: previousStatus };
            v.querySelector('#spReviewUndoText').textContent = text;
            v.querySelector('#spReviewUndo').hidden = false;
            this.undoTimer = setTimeout(() => this.hideUndo(), 12000);
        }

        hideUndo() {
            if (this.undoTimer) { clearTimeout(this.undoTimer); this.undoTimer = null; }
            this.undo = null;
            this.view.querySelector('#spReviewUndo').hidden = true;
        }

        // Puts the last decision back the way it was (waiting, or the earlier approve or reject).
        undoLast() {
            const u = this.undo;
            if (!u) { return; }
            this.hideUndo();
            const body = u.status === 'Pending' ? { Items: u.keys, Reset: true } : { Items: u.keys, Approve: u.status === 'Approved' };
            this.post(body).then(() => {
                toast({ type: 'info', text: 'Put back.' });
                this.loadReview(true);
                this.refreshStatus();
            }).catch(() => toast({ type: 'error', text: 'Undo did not work.' }));
        }

        pickBySureness() {
            const min = parseFloat(this.view.querySelector('#spReviewMin').value);
            const keys = this.review.all.filter((e) => e.Score >= min).map((e) => this.reviewKey(e));
            if (keys.length === 0) { toast({ type: 'info', text: 'Nothing is that sure yet. Try a lower percentage.' }); return; }
            this.sel = new Set(keys);
            this.updateSelection();
            toast({ type: 'info', text: keys.length + (keys.length === 1 ? ' title' : ' titles') + ' selected. Check them, then use Approve selected at the top.' });
        }

        onResume(options) {
            super.onResume(options);
            // Coming back to a tab that is already loaded must not reload: it would jump the list to page one and
            // throw away settings that were changed but not saved.
            if (this.loaded) { this.refreshStatus(); return; }
            loading.show();
            Promise.all([
                ApiClient.getPluginConfiguration(pluginId),
                ApiClient.getUsers(),
                ApiClient.getVirtualFolders(),
                ApiClient.getJSON(ApiClient.getUrl('Localization/ParentalRatings'))
            ]).then((r) => {
                this.config = r[0];
                // Emby 4.10 returns the library list as { Items: [...] }, older servers as a plain array.
                const asList = (x) => Array.isArray(x) ? x : ((x && x.Items) || []);
                // Collections and playlists are listed as "libraries" but hold no media of their own.
                const mediaLibraries = asList(r[2]).filter((l) => l.CollectionType !== 'boxsets' && l.CollectionType !== 'playlists');
                this.render(asList(r[1]), mediaLibraries, asList(r[3]));
                this.setDirty(false);
                this.loaded = true;
                this.fillReviewHolidays();
                this.fillMoveSelect();
                this.refreshStatus();
                this.loadReview();
                loading.hide();
            }).catch((err) => {
                loading.hide();
                console.error('Seasonal Pass: settings could not be loaded', err);
                const why = err && (err.message || (err.status ? 'HTTP ' + err.status : ''));
                toast({ type: 'error', text: 'The settings could not be loaded.' + (why ? ' (' + why + ')' : '') });
            });
        }

        onPause() {
            super.onPause();
            if (this.pollTimer) { clearTimeout(this.pollTimer); this.pollTimer = null; }
        }
    };
});
