/*
 * PgDataViewer.view.Viewport
 *
 * Entspricht der Startseite (Index.cshtml) aus der Razor-Pages-Version:
 * Kopfzeile mit Benutzer/Abmelden sowie "+ Neues Fenster öffnen". Die
 * eigentlichen Tabellen-Fenster (PgDataViewer.view.TableWindow) schweben
 * als Ext.window.Window über dieser Fläche (MDI-Stil).
 *
 * Bewusst mit layout:'border' + region:'north'/'center' statt tbar/
 * dockedItems direkt auf dem Viewport: Ext.container.Viewport ist ein
 * einfacher Container (kein Panel) und unterstützt geneigte Docking-Configs
 * (tbar/dockedItems) nicht zuverlässig – die Border-Layout-Variante ist der
 * robuste, überall funktionierende Standardweg für einen App-Rahmen.
 *
 * Instance-Configs: username, schema, apiDataUrl, logoutUrl, loginUrl
 */
Ext.define('PgDataViewer.view.Viewport', {
    extend: 'Ext.container.Viewport',
    xtype: 'pgv-viewport',

    layout: 'border',

    initComponent: function () {
        var me = this;
        me.windowCascadeCount = 0;

        me.items = [
            {
                xtype: 'toolbar',
                region: 'north',
                items: [
                    { xtype: 'tbtext', text: 'PgDataViewer', style: 'font-weight:600;font-size:14px;' },
                    { xtype: 'tbtext', text: 'Tabelle: ' + Ext.String.htmlEncode(me.schema.tableName), margin: '0 0 0 16' },
                    { xtype: 'tbspacer', width: 24 },
                    {
                        text: '+ Neues Fenster öffnen',
                        handler: me.openNewTableWindow,
                        scope: me
                    },
                    '->',
                    { xtype: 'tbtext', text: 'Angemeldet als ' + Ext.String.htmlEncode(me.username) },
                    { text: 'Abmelden', margin: '0 0 0 12', handler: me.onLogout, scope: me }
                ]
            },
            {
                xtype: 'container',
                region: 'center',
                cls: 'pgv-viewport-body',
                html:
                    '<div class="pgv-welcome">' +
                    '<h1 style="margin-top:0">PgDataViewer</h1>' +
                    '<p>Über den Button oben öffnest du ein neues, unabhängiges Fenster mit einer ' +
                    'Live-Sicht auf die Tabelle. Jedes Fenster hat sein eigenes Autorefresh und eigene ' +
                    'Filter – du kannst beliebig viele gleichzeitig geöffnet lassen, z. B. für ' +
                    'unterschiedliche Filterkombinationen.</p>' +
                    '</div>'
            }
        ];

        me.callParent(arguments);
    },

    openNewTableWindow: function () {
        var me = this;
        var offset = (me.windowCascadeCount % 8) * 28;
        me.windowCascadeCount++;

        var win = Ext.create('PgDataViewer.view.TableWindow', {
            schema: me.schema,
            apiDataUrl: me.apiDataUrl,
            loginUrl: me.loginUrl,
            x: 40 + offset,
            y: 40 + offset,
            onOpenNewWindowRequested: function () { me.openNewTableWindow(); }
        });
        win.show();
        return win;
    },

    onLogout: function () {
        var me = this;
        Ext.Ajax.request({
            url: me.logoutUrl,
            method: 'POST',
            callback: function () {
                window.location.href = me.loginUrl;
            }
        });
    }
});
