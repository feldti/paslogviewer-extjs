/*
 * Bootstrap der PgDataViewer-ExtJS-App. Bewusst OHNE Ext.application()/
 * Sencha-Cmd-Projektgerüst (app.json, Ext.Loader-Pfade) – die App wird
 * stattdessen klassisch per <script>-Tags geladen (siehe index.html) und
 * hier direkt per Ext.onReady gestartet. Das funktioniert mit jeder
 * ext-all.js/ext-all-debug.js (Classic Toolkit) ohne zusätzliches Tooling.
 *
 * Alle URLs sind bewusst RELATIV (kein führendes "/"): Login-Seite, API und
 * App-Shell liegen alle im selben wwwroot, dadurch funktioniert die App
 * unverändert auch hinter einem Reverse-Proxy unter einem Unterpfad.
 */
Ext.onReady(function () {
    'use strict';

    var apiSessionUrl = 'api/auth/session';
    var apiSchemaUrl = 'api/schema';
    var apiDataUrl = 'api/data';
    var apiLogoutUrl = 'api/auth/logout';
    var loginUrl = 'login.html';

    Ext.Ajax.request({
        url: apiSessionUrl,
        method: 'GET',
        headers: { 'Accept': 'application/json' },
        callback: function (options, success, response) {
            if (response.status === 401 || !success) {
                window.location.href = loginUrl;
                return;
            }

            var session = Ext.decode(response.responseText);

            Ext.Ajax.request({
                url: apiSchemaUrl,
                method: 'GET',
                headers: { 'Accept': 'application/json' },
                callback: function (options2, success2, response2) {
                    if (response2.status === 401) {
                        window.location.href = loginUrl;
                        return;
                    }
                    if (!success2) {
                        Ext.Msg.alert('Fehler', 'Konfiguration (/api/schema) konnte nicht geladen werden.');
                        return;
                    }

                    var schema = Ext.decode(response2.responseText);

                    Ext.create('PgDataViewer.view.Viewport', {
                        username: session.username,
                        schema: schema,
                        apiDataUrl: apiDataUrl,
                        logoutUrl: apiLogoutUrl,
                        loginUrl: loginUrl
                    });
                }
            });
        }
    });
});
