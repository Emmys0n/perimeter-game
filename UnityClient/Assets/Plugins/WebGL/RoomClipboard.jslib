mergeInto(LibraryManager.library, {
    PerimeterCopyRoomCode: function (pointer) {
        var focused = document.activeElement;
        var input = document.createElement('textarea');
        input.value = UTF8ToString(pointer);
        input.setAttribute('readonly', '');
        input.style.position = 'fixed';
        input.style.opacity = '0';
        document.body.appendChild(input);
        input.select();
        try {
            return document.execCommand('copy') ? 1 : 0;
        } catch (error) {
            return 0;
        } finally {
            document.body.removeChild(input);
            if (focused) focused.focus();
        }
    }
});
