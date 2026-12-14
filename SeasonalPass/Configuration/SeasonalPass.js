define(['baseView', 'loading', 'toast'], function (BaseView, loading, toast) {
    'use strict';

    const pluginId = 'c23ebe2c-4898-4d05-812e-63ab06f11886';
    const REVIEW_PAGE = 50;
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
            this.reviewSkip = 0;
            const q = (s) => view.querySelector(s);

            q('#spSave').addEventListener('click', () => this.save(false));
            q('#spScan').addEventListener('click', () => this.save(true));

            // tabs
            Array.prototype.forEach.call(view.querySelectorAll('.sp-tab'), (t) => t.addEventListener('click', () => this.showTab(t.getAttribute('data-tab'))));
            q('#spStatPendingTile').addEventListener('click', () => this.showTab('review'));

            // review
            fillSeg(q('#spReviewStatus'), [
                { value: 'Pending', label: 'Waiting for review' }, { value: 'Approved', label: 'Approved' }, { value: 'Rejected', label: 'Rejected' }], 'Pending');
            const again = () => { this.reviewSkip = 0; this.loadReview(); };
            q('#spReviewStatus').addEventListener('change', again);
            q('#spReviewHoliday').addEventListener('change', again);
            q('#spReviewPrev').addEventListener('click', () => { this.reviewSkip = Math.max(0, this.reviewSkip - REVIEW_PAGE); this.loadReview(); });
            q('#spReviewNext').addEventListener('click', () => { this.reviewSkip += REVIEW_PAGE; this.loadReview(); });
            q('#spReviewApprove').addEventListener('click', () => this.decide(true));
            q('#spReviewReject').addEventListener('click', () => this.decide(false));
            q('#spReviewAll').addEventListener('change', (e) => {
                view.querySelectorAll('.spReviewPick').forEach((x) => { x.checked = e.target.checked; });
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
                ? 'Scans only plan changes. Nothing is tagged and no row is added or removed. Read the results, then turn this off to go live.'
                : 'Scans tag titles, and home-screen rows switch on and off with the calendar.';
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
            v.querySelector('#spUnrated').checked = !!c.UnratedIsFamily;
            v.querySelector('#spHorror').checked = c.ExcludeHorrorFromFamily !== false;
            v.querySelector('#spUseTmdb').checked = !!c.UseTmdb;
            v.querySelector('#spTmdbToken').value = '';
            v.querySelector('#spTmdbClear').checked = false;
            this.updateBanner();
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
            const counts = { Pending: s.Pending || 0, Approved: s.Approved || 0, Rejected: s.Rejected || 0 };
            const names = { Pending: 'Waiting for review', Approved: 'Approved', Rejected: 'Rejected' };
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
                c.Users.push({ UserId: id, Content: card.querySelector('.spUserLevel').getAttribute('data-value'), HiddenLibraryIds: hidden });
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

        loadReview() {
            const v = this.view;
            const status = v.querySelector('#spReviewStatus').getAttribute('data-value');
            const holiday = v.querySelector('#spReviewHoliday').value;
            const params = { Status: status, Skip: this.reviewSkip, Take: REVIEW_PAGE };
            if (holiday) { params.Holiday = holiday; }
            return ApiClient.getJSON(ApiClient.getUrl('SeasonalPass/Review', params)).then((r) => this.renderReview(r, status));
        }

        renderReview(r, status) {
            const v = this.view;
            const box = v.querySelector('#spReviewList');
            box.textContent = '';
            v.querySelector('#spReviewAll').checked = false;
            const items = r.Items || [];
            if (items.length === 0 && this.reviewSkip > 0) { this.reviewSkip = 0; return this.loadReview(); }
            const holidayNames = {};
            (this.config.Holidays || []).forEach((h) => { holidayNames[h.Key] = h.DisplayName; });
            items.forEach((e) => {
                const row = el('label', { class: 'sp-review-item' });
                const pick = el('input', { type: 'checkbox', class: 'spReviewPick', 'data-id': e.ItemId + ':' + e.Holiday });
                row.appendChild(pick);
                const main = el('div', { class: 'sp-review-main' });
                const title = el('div', { class: 'sp-review-title' }, e.Name);
                title.appendChild(el('span', { class: 'sp-pill' }, String(e.Type || '').toLowerCase()));
                main.appendChild(title);
                if (e.SeriesName) { main.appendChild(el('div', { class: 'sp-review-series' }, e.SeriesName)); }
                main.appendChild(el('div', { class: 'sp-review-reasons' }, (e.Reasons || []).join(', ')));
                row.appendChild(main);
                const meta = el('div', { class: 'sp-review-meta' });
                meta.appendChild(el('span', { class: 'sp-pill' }, holidayNames[e.Holiday] || e.Holiday));
                const pct = Math.round(e.Score * 100);
                const meter = el('div', { class: 'sp-meter', title: pct + '% sure' });
                meter.appendChild(el('i', { style: 'width:' + Math.max(4, Math.min(100, pct)) + '%' }));
                meta.appendChild(meter);
                meta.appendChild(el('span', {}, pct + '% sure'));
                row.appendChild(meta);
                box.appendChild(row);
            });
            if (items.length === 0) {
                const empty = el('div', { class: 'sp-empty' });
                empty.appendChild(el('span', { class: 'sp-emoji', 'aria-hidden': 'true' }, status === 'Pending' ? '✅' : '📭'));
                empty.appendChild(el('div', {}, status === 'Pending' ? 'Nothing is waiting for review.' : 'Nothing here yet.'));
                box.appendChild(empty);
            }
            const from = items.length === 0 ? 0 : this.reviewSkip + 1;
            v.querySelector('#spReviewInfo').textContent = r.Total === 0 ? '' : 'Showing ' + from + ' to ' + (this.reviewSkip + items.length) + ' of ' + r.Total + '.';
            v.querySelector('#spReviewPrev').disabled = this.reviewSkip === 0;
            v.querySelector('#spReviewNext').disabled = this.reviewSkip + items.length >= r.Total;
            v.querySelector('#spReviewApprove').disabled = items.length === 0;
            v.querySelector('#spReviewReject').disabled = items.length === 0;
        }

        decide(approve) {
            const picked = Array.prototype.map.call(this.view.querySelectorAll('.spReviewPick:checked'), (x) => x.getAttribute('data-id'));
            if (picked.length === 0) { toast({ type: 'info', text: 'Check at least one title first.' }); return; }
            loading.show();
            ApiClient.ajax({
                type: 'POST', url: ApiClient.getUrl('SeasonalPass/Review/Decide'), dataType: 'json',
                contentType: 'application/json', data: JSON.stringify({ Items: picked, Approve: approve })
            }).then((r) => {
                loading.hide();
                toast({ type: 'info', text: (approve ? 'Approved ' : 'Rejected ') + r.Updated + '. The tags change on the next scan.' });
                this.loadReview();
                this.refreshStatus();
            }).catch(() => {
                loading.hide();
                toast({ type: 'error', text: 'The choice was not saved.' });
            });
        }

        onResume(options) {
            super.onResume(options);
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
                this.fillReviewHolidays();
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
