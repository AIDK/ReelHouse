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

    // Containers and video codecs, as canPlayType announces them. Anything not listed is converted.
    const mimeByContainer = [
        ['matroska', 'video/x-matroska'],
        ['webm', 'video/webm'],
        ['mp4', 'video/mp4'],
        ['mov', 'video/mp4']
    ];
    const videoByCodec = {
        h264: 'avc1.640028',
        hevc: 'hvc1.2.4.L120.B0',
        vp9: 'vp09.00.10.08',
        vp8: 'vp8',
        av1: 'av01.0.08M.08'
    };

    // Can this browser play the file's container and video codec? A "yes" is not the end: the page also
    // watches for a missing picture and switches to live streaming if none appears.
    function videoSupported(container, codec) {
        const videoMime = videoByCodec[(codec || '').toLowerCase()];
        const names = (container || '').toLowerCase();
        const entry = mimeByContainer.find(function (e) { return names.indexOf(e[0]) !== -1; });
        if (!videoMime || !entry) {
            return false;
        }
        const probe = document.createElement('video');
        return probe.canPlayType(entry[1] + '; codecs="' + videoMime + '"') !== '';
    }

    // Some browsers claim a codec but play silence or no picture. Chrome reports how much it decoded, so
    // after a few seconds of playing with none, tell the page to switch to a converted stream.
    function guardPlayback(video, dotnetRef, checkAudio, checkPicture) {
        if (!video) {
            return;
        }
        let timer = null;
        const check = function () {
            timer = null;
            if (video.paused || video.ended || video.currentTime < 1) {
                return;
            }
            if (checkPicture && (video.videoWidth === 0
                || (video.getVideoPlaybackQuality && video.getVideoPlaybackQuality().totalVideoFrames === 0))) {
                dotnetRef.invokeMethodAsync('OnNoPictureAsync');
                return;
            }
            if (checkAudio && typeof video.webkitAudioDecodedByteCount === 'number'
                && !video.muted && video.volume !== 0 && video.webkitAudioDecodedByteCount === 0) {
                dotnetRef.invokeMethodAsync('OnSilentAsync');
            }
        };
        video.addEventListener('playing', function () {
            if (timer === null) {
                timer = setTimeout(check, 2500);
            }
        });
        // A phone can say it plays a codec and then refuse the actual file (profile, level or bit depth), which
        // ends in a media error or a video with no picture size, and never reaches "playing". Switch to live
        // streaming at once instead of leaving a black or broken player.
        let switched = false;
        const switchNow = function () {
            if (switched) {
                return;
            }
            switched = true;
            dotnetRef.invokeMethodAsync(checkPicture ? 'OnNoPictureAsync' : 'OnSilentAsync').catch(function () { });
        };
        video.addEventListener('error', function () {
            if (checkPicture || checkAudio) {
                switchNow();
            }
        });
        video.addEventListener('loadedmetadata', function () {
            if (checkPicture && video.videoWidth === 0) {
                switchNow();
            }
        });
        if (video.error && (checkPicture || checkAudio)) {
            switchNow(); // the error happened before this script attached
        }
        if (video.readyState >= 1 && checkPicture && video.videoWidth === 0) {
            switchNow();
        }
        video.addEventListener('pause', function () {
            if (timer !== null) {
                clearTimeout(timer);
                timer = null;
            }
        });
    }

    // Live streaming: hls.js where the browser has no HLS of its own, the browser's HLS otherwise.
    const players = new WeakMap();

    function startLive(video, url, dotnetRef, startPosition) {
        const start = startPosition > 0 ? startPosition : 0;
        stopLive(video);
        if (window.Hls && window.Hls.isSupported()) {
            const hls = new window.Hls({ maxBufferLength: 30, backBufferLength: 30, enableWorker: true, startPosition: start });
            // If the page removes the player (navigation, closed circuit), stop fetching segments.
            const watcher = setInterval(function () {
                if (!video.isConnected) {
                    stopLive(video);
                }
            }, 3000);
            players.set(video, { hls: hls, watcher: watcher });
            hls.on(window.Hls.Events.ERROR, function (event, data) {
                if (data.fatal && video.isConnected) {
                    dotnetRef.invokeMethodAsync('OnLiveErrorAsync');
                }
            });
            hls.loadSource(url);
            hls.attachMedia(video);
            video.play().catch(function () { /* autoplay may need a click */ });
        } else if (video.canPlayType('application/vnd.apple.mpegurl')) {
            video.src = url;
            if (start > 0) {
                video.addEventListener('loadedmetadata', function () { video.currentTime = start; }, { once: true });
            }
            video.play().catch(function () { });
        } else {
            dotnetRef.invokeMethodAsync('OnLiveErrorAsync');
        }
    }

    function stopLive(video) {
        const entry = video ? players.get(video) : null;
        if (entry) {
            clearInterval(entry.watcher);
            entry.hls.destroy();
            players.delete(video);
        }
    }

    function currentTime(video) {
        return video && isFinite(video.currentTime) ? video.currentTime : 0;
    }

    function pause(video) {
        if (video) {
            video.pause();
        }
    }

    // Reports the position to the page every 15 seconds while playing, and when playback pauses, ends or the
    // tab is hidden. Positions under a second are never sent, so a player that has not started yet cannot
    // overwrite saved progress.
    const tracked = new WeakSet();

    function trackProgress(video, dotnetRef) {
        if (!video || tracked.has(video)) {
            return;
        }
        tracked.add(video);
        const send = function (ended) {
            const duration = isFinite(video.duration) ? video.duration : 0;
            const position = ended && duration > 0 ? duration : video.currentTime;
            if (!isFinite(position) || position < 1) {
                return;
            }
            dotnetRef.invokeMethodAsync('SaveProgressAsync', position, duration).catch(function () { });
        };
        const timer = setInterval(function () {
            if (!video.isConnected) {
                clearInterval(timer);
            } else if (!video.paused && !video.ended) {
                send(false);
            }
        }, 15000);
        video.addEventListener('pause', function () {
            if (!video.ended) {
                send(false);
            }
        });
        video.addEventListener('ended', function () {
            send(true);
            dotnetRef.invokeMethodAsync('OnEndedAsync').catch(function () { });
        });
        document.addEventListener('visibilitychange', function () {
            if (document.hidden && video.isConnected && !video.paused && !video.ended) {
                send(false);
            }
        });
    }

    // Moves a direct-play video to a saved position as soon as the browser knows its length.
    function seekWhenReady(video, seconds) {
        if (!video || !(seconds > 0)) {
            return;
        }
        const seek = function () {
            if (video.currentTime < 1) {
                video.currentTime = seconds;
            }
        };
        if (video.readyState >= 1) {
            seek();
        } else {
            video.addEventListener('loadedmetadata', seek, { once: true });
        }
    }

    // Shows one subtitle track (by its element id, "sub-s0") and hides the others. Null turns subtitles off.
    function setSubtitle(video, id) {
        if (!video || !video.textTracks) {
            return;
        }
        const wanted = id ? 'sub-' + id : null;
        for (let i = 0; i < video.textTracks.length; i++) {
            const track = video.textTracks[i];
            track.mode = wanted !== null && track.id === wanted ? 'showing' : 'disabled';
        }
    }

    return {
        setSubtitle: setSubtitle,
        trackProgress: trackProgress,
        seekWhenReady: seekWhenReady,
        currentTime: currentTime,
        pause: pause,
        audioSupported: audioSupported,
        videoSupported: videoSupported,
        guardPlayback: guardPlayback,
        startLive: startLive,
        stopLive: stopLive
    };
})();
