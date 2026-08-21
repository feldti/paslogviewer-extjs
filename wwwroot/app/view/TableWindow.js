/*
 * PgDataViewer.view.TableWindow
 *
 * Entspricht dem "Fenster" aus der Razor-Pages-Version: eine Tabellensicht
 * mit UND-Filterung je Spalte, Autorefresh, änderbarer Zeilenanzahl und
 * "Mehr laden". Hier als schwebendes Ext.window.Window innerhalb der
 * Single-Page-App (MDI-Stil) statt als eigener Browser-Tab.
 *
 * Erwartete Instance-Configs (bei Ext.create(...) übergeben):
 *   schema:     das Objekt von GET /api/schema (columns, defaultPageSize, ...)
 *   apiDataUrl: relative URL zu /api/data (siehe app.js)
 *   loginUrl:   relative URL zu login.html (für Sitzungsablauf)
 */
Ext.define('PgDataViewer.view.TableWindow', {
    extend: 'Ext.window.Window',
    xtype: 'pgv-tablewindow',

    width: 1000,
    height: 620,
    minWidth: 480,
    minHeight: 320,
    layout: 'fit',
    constrainHeader: true,
    maximizable: true,
    resizable: true,
    closable: true,
    closeAction: 'destroy',

    // --- Hilfsfunktionen für Zellen-Formatierung (angelehnt an formatCell() aus viewer.js) ---

    statics: {
        escapeHtml: function (value) {
            return Ext.String.htmlEncode(String(value));
        },

        formatCellValue: function (value, type) {
            var me = PgDataViewer.view.TableWindow;
            if (value === null || value === undefined || value === '') {
                return '<span class="pgv-cell-null">&mdash;</span>';
            }
            switch (type) {
                case 'Boolean':
                    return (value === true || value === 'true') ? 'Ja' : 'Nein';
                case 'TimestampTz': {
                    var d = new Date(value);
                    if (isNaN(d.getTime())) {
                        return me.escapeHtml(value);
                    }
                    return me.escapeHtml(Ext.Date.format(d, 'd.m.Y H:i:s'));
                }
                case 'Jsonb': {
                    var text = typeof value === 'string' ? value : Ext.encode(value);
                    var truncated = text.length > 80 ? (text.slice(0, 80) + '…') : text;
                    return '<span class="pgv-cell-json" title="' + me.escapeHtml(text) + '">' +
                        me.escapeHtml(truncated) + '</span>';
                }
                default:
                    return me.escapeHtml(value);
            }
        }
    },

    initComponent: function () {
        var me = this;

        me.currentLimit = me.schema.defaultPageSize;
        me.refreshSeconds = me.schema.defaultRefreshSeconds;
        me.autoRefreshEnabled = true;
        me.isFetching = false;
        me.sessionExpired = false;
        me.timerHandle = null;
        me.filterFields = {}; // columnName -> Ext-Feld (bzw. columnName_from/_to bei Zeitstempeln)

        me.title = 'PgDataViewer – ' + (me.schema.tableName || 'Tabelle');

        me.store = Ext.create('Ext.data.Store', {
            fields: Ext.Array.map(me.schema.columns, function (c) { return { name: c.name, type: 'auto' }; }),
            data: []
        });

        me.grid = Ext.create('Ext.grid.Panel', {
            store: me.store,
            border: false,
            viewConfig: { stripeRows: true, preserveScrollOnRefresh: true },
            columns: me.buildGridColumns()
        });

        me.items = [me.grid];
        me.tbar = me.buildTopToolbar();
        me.bbar = me.buildBottomToolbar();
        me.dockedItems = [me.buildFilterPanel()];

        me.callParent(arguments);

        me.on('afterrender', me.onWindowShown, me);
        me.on('destroy', me.onWindowDestroyed, me);
    },

    buildGridColumns: function () {
        var me = this;
        return Ext.Array.map(me.schema.columns, function (col) {
            return {
                text: col.label,
                dataIndex: col.name,
                tooltip: col.name,
                minWidth: 140,
                flex: 1,
                renderer: function (value) {
                    return PgDataViewer.view.TableWindow.formatCellValue(value, col.type);
                }
            };
        });
    },

    buildFilterPanel: function () {
        var me = this;
        var items = [];

        Ext.Array.each(me.schema.columns, function (col) {
            var rowItems = [{
                xtype: 'component',
                html: '<div class="pgv-filter-label">' + Ext.String.htmlEncode(col.label) +
                      '</div><div class="pgv-filter-technical">' + Ext.String.htmlEncode(col.name) + '</div>',
                width: 180
            }];

            if (col.type === 'Boolean') {
                var combo = Ext.create('Ext.form.field.ComboBox', {
                    flex: 1,
                    editable: false,
                    queryMode: 'local',
                    valueField: 'v',
                    displayField: 'd',
                    value: '',
                    store: {
                        fields: ['v', 'd'],
                        data: [{ v: '', d: 'Alle' }, { v: 'true', d: 'Ja' }, { v: 'false', d: 'Nein' }]
                    }
                });
                me.filterFields[col.name] = combo;
                rowItems.push(combo);
            } else if (col.type === 'TimestampTz') {
                var fromField = Ext.create('Ext.form.field.Text', {
                    flex: 1,
                    emptyText: 'von, z. B. 2026-08-01 00:00:00'
                });
                var toField = Ext.create('Ext.form.field.Text', {
                    flex: 1,
                    margin: '0 0 0 6',
                    emptyText: 'bis, z. B. 2026-08-31 23:59:59'
                });
                me.filterFields[col.name + '_from'] = fromField;
                me.filterFields[col.name + '_to'] = toField;
                rowItems.push(fromField, toField);
            } else if (col.type === 'Integer' || col.type === 'BigInt') {
                var numField = Ext.create('Ext.form.field.Text', {
                    flex: 1,
                    emptyText: 'z. B. 5, >=10, <=100, 10-50'
                });
                me.filterFields[col.name] = numField;
                rowItems.push(numField);
            } else {
                var textField = Ext.create('Ext.form.field.Text', {
                    flex: 1,
                    emptyText: 'enthält …'
                });
                me.filterFields[col.name] = textField;
                rowItems.push(textField);
            }

            items.push({
                xtype: 'container',
                layout: 'hbox',
                margin: '0 0 6 0',
                items: rowItems
            });
        });

        me.filterPanel = Ext.create('Ext.panel.Panel', {
            dock: 'top',
            title: 'Filter (UND-Verknüpfung)',
            bodyPadding: 10,
            collapsible: true,
            collapsed: false,
            autoScroll: true,
            maxHeight: 300,
            items: items
        });

        return me.filterPanel;
    },

    buildTopToolbar: function () {
        var me = this;
        return [
            { text: 'Filter anwenden', handler: me.onApplyFilters, scope: me },
            { text: 'Filter zurücksetzen', handler: me.onResetFilters, scope: me },
            '->',
            { xtype: 'tbtext', text: 'Zeilen' },
            Ext.create('Ext.form.field.Number', {
                width: 90,
                minValue: 1,
                maxValue: me.schema.maxRowLimit,
                value: me.schema.defaultPageSize,
                hideTrigger: false,
                listeners: { change: { fn: me.onPageSizeChanged, scope: me, buffer: 400 } },
                itemId: 'pageSizeField'
            }),
            { xtype: 'tbspacer', width: 10 },
            Ext.create('Ext.form.field.Checkbox', {
                boxLabel: 'Autorefresh',
                checked: true,
                listeners: { change: { fn: me.onAutoRefreshToggled, scope: me } },
                reference: 'autoRefreshCheckbox'
            }),
            { xtype: 'tbtext', text: 'alle' },
            Ext.create('Ext.form.field.ComboBox', {
                width: 70,
                editable: false,
                queryMode: 'local',
                valueField: 'v',
                displayField: 'd',
                value: me.schema.defaultRefreshSeconds,
                store: {
                    fields: ['v', 'd'],
                    data: [
                        { v: 2, d: '2s' }, { v: 5, d: '5s' }, { v: 10, d: '10s' },
                        { v: 30, d: '30s' }, { v: 60, d: '60s' }
                    ]
                },
                listeners: { change: { fn: me.onRefreshIntervalChanged, scope: me } },
                reference: 'refreshIntervalCombo'
            }),
            { text: 'Jetzt aktualisieren', handler: me.onRefreshNow, scope: me },
            { text: '+ Neues Fenster', handler: me.onOpenNewWindow, scope: me }
        ];
    },

    buildBottomToolbar: function () {
        var me = this;
        me.statusTextItem = Ext.create('Ext.toolbar.TextItem', { text: 'Lädt Daten …' });
        return [
            me.statusTextItem,
            '->',
            { text: 'Mehr laden', handler: me.onLoadMore, scope: me }
        ];
    },

    // --- Datenzugriff --------------------------------------------------------

    collectFilterParams: function () {
        var me = this;
        var params = {};
        Ext.Object.each(me.filterFields, function (name, field) {
            var value = field.getValue();
            if (value !== null && value !== undefined && String(value).trim() !== '') {
                params[name] = value;
            }
        });
        return params;
    },

    setStatus: function (text, isError) {
        var me = this;
        me.statusTextItem.setText(text);
        me.statusTextItem.getEl().setStyle('color', isError ? '#dc2626' : '');
    },

    fetchAndRender: function () {
        var me = this;
        if (me.isFetching || me.sessionExpired || me.destroying || me.destroyed) {
            return;
        }
        me.isFetching = true;
        me.setStatus('Lädt Daten …', false);

        var params = me.collectFilterParams();
        params.limit = me.currentLimit;

        Ext.Ajax.request({
            url: me.apiDataUrl,
            method: 'GET',
            params: params,
            headers: { 'Accept': 'application/json' },
            callback: function (options, success, response) {
                me.isFetching = false;

                if (response.status === 401) {
                    me.handleSessionExpired();
                    return;
                }
                if (!success || response.status >= 400) {
                    var msg = 'HTTP ' + response.status;
                    try {
                        var errBody = Ext.decode(response.responseText, true);
                        if (errBody && errBody.error) { msg = errBody.error; }
                    } catch (e) { /* ignorieren, Standardmeldung verwenden */ }
                    me.setStatus('Fehler beim Laden: ' + msg, true);
                    return;
                }

                var data;
                try {
                    data = Ext.decode(response.responseText);
                } catch (e) {
                    me.setStatus('Fehler beim Verarbeiten der Antwort.', true);
                    return;
                }

                me.renderRows(data);
                me.updateStatusAfterLoad(data);
            }
        });
    },

    renderRows: function (data) {
        var me = this;
        var order = Ext.Array.map(me.schema.columns, function (c) { return c.name; });
        var indexMap = Ext.Array.map(order, function (name) { return Ext.Array.indexOf(data.columns, name); });

        var records = Ext.Array.map(data.rows, function (row) {
            var obj = {};
            Ext.Array.each(order, function (name, i) {
                var idx = indexMap[i];
                obj[name] = idx >= 0 ? row[idx] : null;
            });
            return obj;
        });

        me.store.loadData(records, false);
    },

    updateStatusAfterLoad: function (data) {
        var me = this;
        var now = new Date();
        var text = 'Zuletzt aktualisiert: ' + Ext.Date.format(now, 'H:i:s') +
            ' · ' + data.rows.length + ' Zeile(n) geladen (Limit ' + data.limit + ')';
        if (data.hasMore) {
            text += ' · weitere Zeilen verfügbar – „Mehr laden“';
        }
        me.setStatus(text, false);
    },

    handleSessionExpired: function () {
        var me = this;
        if (me.sessionExpired) { return; }
        me.sessionExpired = true;
        me.autoRefreshEnabled = false;
        if (me.timerHandle) { clearTimeout(me.timerHandle); }
        me.setStatus('Sitzung abgelaufen – bitte neu anmelden. Weiterleitung …', true);
        window.location.href = me.loginUrl + '?returnUrl=' + encodeURIComponent(window.location.href);
    },

    // --- Autorefresh -----------------------------------------------------

    scheduleNext: function () {
        var me = this;
        if (me.timerHandle) {
            clearTimeout(me.timerHandle);
            me.timerHandle = null;
        }
        if (!me.autoRefreshEnabled || me.sessionExpired || me.destroying || me.destroyed) {
            return;
        }
        me.timerHandle = setTimeout(function () {
            me.fetchAndRender();
            me.scheduleNext();
        }, me.refreshSeconds * 1000);
    },

    // --- Event-Handler -----------------------------------------------------

    onWindowShown: function () {
        var me = this;
        me.fetchAndRender();
        me.scheduleNext();
    },

    onWindowDestroyed: function () {
        var me = this;
        if (me.timerHandle) {
            clearTimeout(me.timerHandle);
            me.timerHandle = null;
        }
    },

    onApplyFilters: function () {
        var me = this;
        var pageSizeField = me.down('#pageSizeField');
        me.currentLimit = me.clampPageSize(pageSizeField.getValue());
        pageSizeField.setValue(me.currentLimit);
        me.fetchAndRender();
        me.scheduleNext();
    },

    onResetFilters: function () {
        var me = this;
        Ext.Object.each(me.filterFields, function (name, field) { field.setValue(''); });
        me.onApplyFilters();
    },

    onPageSizeChanged: function () {
        this.onApplyFilters();
    },

    clampPageSize: function (value) {
        var me = this;
        var n = parseInt(value, 10);
        if (!isFinite(n) || isNaN(n) || n < 1) {
            n = me.schema.defaultPageSize;
        }
        return Math.min(Math.max(n, 1), me.schema.maxRowLimit);
    },

    onAutoRefreshToggled: function (checkbox, checked) {
        var me = this;
        me.autoRefreshEnabled = checked;
        me.scheduleNext();
    },

    onRefreshIntervalChanged: function (combo, newValue) {
        var me = this;
        me.refreshSeconds = parseInt(newValue, 10) || me.schema.defaultRefreshSeconds;
        me.scheduleNext();
    },

    onRefreshNow: function () {
        var me = this;
        me.fetchAndRender();
        me.scheduleNext();
    },

    onLoadMore: function () {
        var me = this;
        me.currentLimit = Math.min(me.currentLimit + me.schema.loadMoreStep, me.schema.maxRowLimit);
        var pageSizeField = me.down('#pageSizeField');
        pageSizeField.setValue(me.currentLimit);
        me.fetchAndRender();
        me.scheduleNext();
    },

    onOpenNewWindow: function () {
        var me = this;
        if (Ext.isFunction(me.onOpenNewWindowRequested)) {
            me.onOpenNewWindowRequested();
        }
    }
});
