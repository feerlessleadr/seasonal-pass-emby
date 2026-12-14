define(['baseView', 'loading', 'toast', 'emby-input', 'emby-button', 'emby-checkbox', 'emby-select'], function (BaseView, loading, toast) {
    'use strict';

    const pluginId = 'c23ebe2c-4898-4d05-812e-63ab06f11886';
    const REVIEW_PAGE = 50;

    function el(tag, attrs, text) {
        const e = document.createElement(tag);
        Object.keys(attrs || {}).forEach((k) => e.setAttribute(k, attrs[k]));
        if (text !== undefined) { e.textContent = text; }
        return e;
    }

    // Emby writes a tag change into a .nfo file next to the media when the library saves metadata locally.
    function savesNfo(lib) { return !!(lib.LibraryOptions && lib.LibraryOptions.SaveLocalMetadata); }

    // A labelled checkbox built with DOM calls (names come from the server, so no innerHTML).
    function checkbox(cls, dataId, label, checked) {
        const wrap = el('div', { class: 'checkboxContainer' });
        const lab = el('label');
        const input = el('input', { type: 'checkbox', class: cls, 'data-id': dataId });
        input.setAttribute('is', 'emby-checkbox');
        input.checked = !!checked;
        lab.appendChild(input);
        lab.appendChild(el('span', {}, label));
        wrap.appendChild(lab);
        return wrap;
    }

    return class extends BaseView {
        constructor(view, params) {
            super(view, params);
            this.config = null;
            view.querySelector('#spSave').addEventListener('click', () => this.save(false));
            view.querySelector('#spScan').addEventListener('click', () => this.save(true));
            this.reviewSkip = 0;
            const again = () => { this.reviewSkip = 0; this.loadReview(); };
            view.querySelector('#spReviewStatus').addEventListener('change', again);
            view.querySelector('#spReviewHoliday').addEventListener('change', again);
            view.querySelector('#spReviewPrev').addEventListener('click', () => { this.reviewSkip = Math.max(0, this.reviewSkip - REVIEW_PAGE); this.loadReview(); });
            view.querySelector('#spReviewNext').addEventListener('click', () => { this.reviewSkip += REVIEW_PAGE; this.loadReview(); });
            view.querySelector('#spReviewApprove').addEventListener('click', () => this.decide(true));
            view.querySelector('#spReviewReject').addEventListener('click', () => this.decide(false));
            view.querySelector('#spReviewAll').addEventListener('change', (e) => {
                view.querySelectorAll('.spReviewPick').forEach((x) => { x.checked = e.target.checked; });
            });
        }

        render(users, libraries, ratings) {
            const v = this.view;
            const c = this.config;
            v.querySelector('#spDryRun').checked = !!c.DryRun;
            v.querySelector('#spTagPrefix').value = c.TagPrefix || 'holiday-';
            v.querySelector('#spUnrated').checked = !!c.UnratedIsFamily;
            v.querySelector('#spHorror').checked = c.ExcludeHorrorFromFamily !== false;
            v.querySelector('#spUseTmdb').checked = !!c.UseTmdb;
            v.querySelector('#spTmdbToken').value = '';
            v.querySelector('#spTmdbClear').checked = false;
            v.querySelector('#spTmdbSaved').textContent = c.TmdbToken ? 'A token is saved on the server. Leave this blank to keep it, or type a new one to replace it.' : 'No token saved yet. The token is stored only in this server plugin settings and is never shown again.';

            // libraries to scan
            const scan = new Set((c.IncludedLibraryIds || []).map(String));
            const libBox = v.querySelector('#spLibraries');
            libBox.textContent = '';
            libraries.forEach((l) => libBox.appendChild(checkbox('spLib', l.ItemId, savesNfo(l) ? l.Name + ' (saves .nfo files: tags will be written next to the media)' : l.Name, scan.has(String(l.ItemId)))));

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

            // users
            const byId = {};
            (c.Users || []).forEach((u) => { byId[u.UserId.toLowerCase()] = u; });
            const userBox = v.querySelector('#spUsers');
            userBox.textContent = '';
            users.forEach((u) => {
                const s = byId[u.Id.toLowerCase()];
                const row = el('div', { class: 'spUserRow', 'data-id': u.Id, style: 'margin-bottom:1em;' });
                row.appendChild(checkbox('spUserOn', u.Id, u.Name, !!s));
                const level = el('select', { class: 'spUserLevel', 'data-id': u.Id });
                level.setAttribute('is', 'emby-select');
                level.setAttribute('label', 'Content for ' + u.Name);
                level.appendChild(el('option', { value: 'FamilyOnly' }, 'Family friendly only'));
                level.appendChild(el('option', { value: 'Everything' }, 'Everything'));
                level.value = s && s.Content === 'Everything' ? 'Everything' : 'FamilyOnly';
                row.appendChild(level);
                const hidden = new Set(s ? (s.HiddenLibraryIds || []).map(String) : []);
                const details = el('details');
                details.appendChild(el('summary', {}, 'Hide libraries from ' + u.Name + "'s rows"));
                libraries.forEach((l) => details.appendChild(checkbox('spUserHide', l.ItemId, l.Name, hidden.has(String(l.ItemId)))));
                row.appendChild(details);
                userBox.appendChild(row);
            });

            // holidays
            const hBox = v.querySelector('#spHolidays');
            hBox.textContent = '';
            (c.Holidays || []).forEach((h, i) => {
                const row = el('div', { style: 'margin-bottom:.5em;' });
                row.appendChild(checkbox('spHoliday', String(i), h.DisplayName, h.Enabled));
                const layout = el('select', { class: 'spLayout', 'data-i': String(i) });
                layout.setAttribute('is', 'emby-select');
                layout.setAttribute('label', h.DisplayName + ' layout');
                layout.appendChild(el('option', { value: 'TwoRows' }, 'Two rows: Movies and Episodes'));
                layout.appendChild(el('option', { value: 'OneRow' }, 'One mixed row'));
                layout.value = h.Layout === 'OneRow' ? 'OneRow' : 'TwoRows';
                row.appendChild(layout);
                hBox.appendChild(row);
            });
        }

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
            c.IncludedLibraryIds = Array.prototype.map.call(v.querySelectorAll('.spLib:checked'), (x) => x.getAttribute('data-id'));
            c.Users = [];
            v.querySelectorAll('.spUserRow').forEach((row) => {
                if (!row.querySelector('.spUserOn').checked) { return; }
                c.Users.push({
                    UserId: row.getAttribute('data-id'),
                    Content: row.querySelector('.spUserLevel').value,
                    HiddenLibraryIds: Array.prototype.map.call(row.querySelectorAll('.spUserHide:checked'), (x) => x.getAttribute('data-id'))
                });
            });
            v.querySelectorAll('.spHoliday').forEach((x) => {
                const h = c.Holidays[parseInt(x.getAttribute('data-id'), 10)];
                h.Enabled = x.checked;
            });
            v.querySelectorAll('.spLayout').forEach((x) => { c.Holidays[parseInt(x.getAttribute('data-i'), 10)].Layout = x.value; });
            return c;
        }

        save(thenScan) {
            loading.show();
            ApiClient.updatePluginConfiguration(pluginId, this.collect()).then(() => {
                loading.hide();
                toast({ type: 'info', text: 'Settings saved.' });
                if (thenScan) { this.startScan(); }
            }).catch(() => {
                loading.hide();
                toast({ type: 'error', text: 'The settings were not saved.' });
            });
        }

        startScan() {
            ApiClient.ajax({ type: 'POST', url: ApiClient.getUrl('SeasonalPass/Scan'), dataType: 'json' }).then(() => {
                this.refreshStatus();
            });
        }

        refreshStatus() {
            ApiClient.getJSON(ApiClient.getUrl('SeasonalPass/Status')).then((s) => {
                const l = s.LastScan || {};
                const box = this.view.querySelector('#spScanStatus');
                const samples = this.view.querySelector('#spScanSamples');
                if (!l.AtUtc || l.AtUtc.indexOf('0001') === 0) { box.textContent = 'No scan yet.'; samples.textContent = ''; return; }
                const when = new Date(l.AtUtc).toLocaleString();
                box.textContent = (l.Running ? 'Scanning... ' : '') + when + (l.DryRun ? ' (dry run: nothing was changed)' : '') +
                    ': looked at ' + l.Scanned + ', tags to add ' + l.TagsAdded + ', to remove ' + l.TagsRemoved +
                    ', waiting for review ' + (s.Pending || 0) + (l.Warning ? '. ' + l.Warning : '') + (l.Error ? '. Error: ' + l.Error : '');
                samples.textContent = (l.Samples || []).join('\n');
                if (l.Running) { this.pollTimer = setTimeout(() => this.refreshStatus(), 2000); }
            });
        }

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
            const status = v.querySelector('#spReviewStatus').value;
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
            items.forEach((e) => {
                const who = (e.SeriesName ? e.SeriesName + ' - ' : '') + e.Name + ' (' + e.Type.toLowerCase() + ')';
                const wrap = checkbox('spReviewPick', e.ItemId + ':' + e.Holiday, who, false);
                wrap.appendChild(el('div', { class: 'fieldDescription checkboxFieldDescription' },
                    e.Holiday + ', ' + Math.round(e.Score * 100) + '% sure: ' + (e.Reasons || []).join(', ')));
                box.appendChild(wrap);
            });
            const from = items.length === 0 ? 0 : this.reviewSkip + 1;
            v.querySelector('#spReviewInfo').textContent = r.Total === 0
                ? (status === 'Pending' ? 'Nothing is waiting for review.' : 'Nothing here yet.')
                : 'Showing ' + from + ' to ' + (this.reviewSkip + items.length) + ' of ' + r.Total + '.';
            v.querySelector('#spReviewPrev').disabled = this.reviewSkip === 0;
            v.querySelector('#spReviewNext').disabled = this.reviewSkip + items.length >= r.Total;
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
                this.refreshStatus();
                this.fillReviewHolidays();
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

