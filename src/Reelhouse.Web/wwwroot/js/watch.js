// Helpers for the watch page. Nothing here reads files or sends data anywhere.
window.reelhouseWatch = (function () {
    // How each stored audio codec name is announced to canPlayType inside an MP4 container.
    // Dolby (ac3, eac3), DTS and TrueHD are deliberately absent: some Chrome installs answer "yes" for
    // Dolby through the operating system and then play silence, so the page never trusts the browser
    // for them and always makes an AAC copy.
    const mimeByCodec = {
        aac: 'mp4a.40.2',
        mp3: 'mp3',
        opus: 'opus',
        flac: 'flac',
        vorbis: 'vorbis'
    };

    function audioSupported(codec) {
        const mime = mimeByCodec[(codec || '').toLowerCase()];
        if (!mime) {
            return false; // Dolby, dts, truehd and anything unknown are converted
        }
        const probe = document.createElement('video');
        return probe.canPlayType('audio/mp4; codecs="' + mime + '"') !== '';
    }

    // Some browsers claim a codec but play silence. Chrome reports how much audio it decoded, so if
    // playback has run for a few seconds with none, tell the page to switch to the converted copy.
    function guardSilence(video, dotnetRef) {
        if (!video || typeof video.webkitAudioDecodedByteCount !== 'number') {
            return;
        }
        let timer = null;
        const check = function () {
            timer = null;
            if (video.paused || video.ended || video.muted || video.volume === 0 || video.currentTime < 1) {
                return;
            }
            if (video.webkitAudioDecodedByteCount === 0) {
                dotnetRef.invokeMethodAsync('OnSilentAsync');
            }
        };
        video.addEventListener('playing', function () {
            if (timer === null) {
                timer = setTimeout(check, 2500);
            }
        });
        video.addEventListener('pause', function () {
            if (timer !== null) {
                clearTimeout(timer);
                timer = null;
            }
        });
    }

    return { audioSupported: audioSupported, guardSilence: guardSilence };
})();
