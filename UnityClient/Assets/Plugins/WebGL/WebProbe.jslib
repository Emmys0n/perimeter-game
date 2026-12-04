mergeInto(LibraryManager.library, {
    $PerimeterProbe: { socket: null, timer: null },

    PerimeterSendProbe__deps: ['$PerimeterProbe'],
    PerimeterSendProbe: function (targetPointer, messagePointer) {
        var target = UTF8ToString(targetPointer);
        var message = UTF8ToString(messagePointer);
        var address = (window.location.protocol === 'https:' ? 'wss://' : 'ws://') + window.location.host + '/ws';

        clearTimeout(PerimeterProbe.timer);
        if (PerimeterProbe.socket) PerimeterProbe.socket.close();

        var socket = new WebSocket(address);
        PerimeterProbe.socket = socket;

        function finish(method, text) {
            if (PerimeterProbe.socket !== socket) return;
            clearTimeout(PerimeterProbe.timer);
            PerimeterProbe.socket = null;
            socket.close();
            SendMessage(target, method, text);
        }

        PerimeterProbe.timer = setTimeout(function () {
            finish('ProbeFailed', 'Сервер не ответил за 5 секунд.');
        }, 5000);

        socket.onopen = function () { socket.send(message); };
        socket.onmessage = function (event) {
            try {
                var reply = JSON.parse(event.data);
                if (reply.type === 'pong' && reply.requestId === JSON.parse(message).requestId) {
                    finish('ReceiveProbe', event.data);
                    return;
                }
            } catch (error) {
                // The connection completed, but the server did not return the expected JSON.
            }
            finish('ProbeFailed', 'Сервер вернул неожиданный ответ.');
        };
        socket.onerror = socket.onclose = function () {
            finish('ProbeFailed', 'Соединение с сервером прервано.');
        };
    },

    PerimeterCloseProbe__deps: ['$PerimeterProbe'],
    PerimeterCloseProbe: function () {
        clearTimeout(PerimeterProbe.timer);
        var socket = PerimeterProbe.socket;
        PerimeterProbe.socket = null;
        if (socket) socket.close();
    }
});
