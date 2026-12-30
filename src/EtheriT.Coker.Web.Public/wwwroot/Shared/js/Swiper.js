/*************** 
 obj:{
    autoplay:boolen 是否輪播
 }
 .one_swiper／.one_swiper_thumbs 加 data-autoplay="true" 時，沒有明確傳 autoplay:false 就自動播放
 （網站爬蟲匯入的舊站輪播用，舊站輪播原本就會自己切換；後台編輯器傳 false，編輯時不會跑）
 ***************/
//# sourceURL=Swiper.js
function SwiperInit(obj) {
    var config = {
        slidesPerView: 1,
        spaceBetween: 15,
        keyboard: {
            enabled: true,
        },
        // Swiper 11 使用原生 loading="lazy"，預載相鄰 slide 避免切換時空白。
        lazyPreloadPrevNext: 1,
        on: {
            init: function () {
                const swiper = this;
                const setShow = function (event) {
                    event.preventDefault();
                    $(event.currentTarget).parents(".swiper").find(".outside-item").removeClass("show");
                    $(event.currentTarget).parents(".swiper-slide").find(".outside-item").addClass("show");
                }
                const hideShow = function (event) {
                    $(".swiper-slide .outside-item").removeClass("show");
                }
                $(this.el).find(".hover-outside").off("click").on("click", setShow);
                $(this.el).find(".hover-outside").off("mouseover").on("mouseover", setShow);
                $(this.el).find(".hover-outside").off("keydown").on("keydown", function (event) {
                    if (event.key === 'Enter' || event.key === ' ') { // 檢查 Enter 或空白鍵
                        setShow(event);
                    }
                });
                $(this.el).find(".outside-item").off("mouseover").on("mouseover", setShow);
                $(this.el).find(".hover-outside").off("mouseout").on("mouseout", hideShow);
                $(this.el).find(".outside-item").off("mouseout").on("mouseout", hideShow);
                $("body").off("click.disableoutsideItem").off("click.disableoutsideItem").on("click.disableoutsideItem", hideShow)
                this.isLoopActive = this.params.loop;
            },
            slideChange: function () {
                const swiper = this;
                if (swiper.params.loop) {
                    const $swiper = $(swiper.el);
                    const $sliders = $swiper.find(".swiper-slide");
                    const $focusedSlide = $swiper.find(":focus").parents(".swiper-slide");
                    const focusIndex = $sliders.index($focusedSlide);

                    if (typeof (focusIndex) != "undefined" && focusIndex >= 0 && swiper.isLoopActive) {
                        swiper.isLoopActive = false;
                        swiper.loopDestroy();
                    } else if (typeof (focusIndex) == "undefined" && !swiper.isLoopActive) {
                        swiper.isLoopActive = true;
                        swiper.loopCreate();
                    }
                }
            }
        }
    };
    $.fn.extend({
        swiperBindEven: function (swiper, canNext) {

            const checkSlides = function () {
                if (Array.isArray(swiper)) swiper = swiper[swiper.length - 1];
                if (swiper == null || swiper.destroyed || !swiper.slides || !swiper.params) return;
                const totalSlides = swiper.slides.length;
                const slidesPerView = swiper.params.slidesPerView;
                // 檢查導航元素
                const nextEl = swiper.navigation?.nextEl ? swiper.navigation.nextEl : null;
                const prevEl = swiper.navigation?.prevEl ? swiper.navigation.prevEl : null;
                const paginationEl = swiper.pagination?.el;
                if (totalSlides <= slidesPerView) {
                    // 停止自動輪播
                    swiper.autoplay?.stop?.();
                    // 隱藏左右箭頭
                    if (!!nextEl && !Array.isArray(nextEl)) nextEl.classList.add("d-none");
                    if (!!prevEl && !Array.isArray(prevEl)) prevEl.classList.add("d-none");
                    if (!!paginationEl) paginationEl.classList.add("d-none");
                } else {
                    // 確保箭頭可見
                    if (!!nextEl && !Array.isArray(nextEl)) nextEl.classList.remove("d-none");
                    if (!!prevEl && !Array.isArray(prevEl)) prevEl.classList.remove("d-none");
                    if (!!paginationEl) paginationEl.classList.remove("d-none");
                }
            }
            const stop = function () {
                if (!swiper || swiper.destroyed || !swiper.slides) return;
                var activeIndex = swiper.activeIndex;   // 当前活动滑块的索引
                var realIndex = swiper.realIndex;       // 如果使用了循环模式，获取真实的滑块索引
                var activeSlide = swiper.slides[activeIndex]; // 获取当前活动的滑块元素
                if (!activeSlide) return;
                if ($(activeSlide).find("video").length > 0) {
                    return;
                }
                swiper.autoplay?.stop?.()
            }
            const start = function () {
                if (!swiper || swiper.destroyed || !swiper.slides) return;
                var activeIndex = swiper.activeIndex;   // 当前活动滑块的索引
                var realIndex = swiper.realIndex;       // 如果使用了循环模式，获取真实的滑块索引
                var activeSlide = swiper.slides[activeIndex]; // 获取当前活动的滑块元素
                if (!activeSlide) return;

                if ($(activeSlide).find("video").length > 0) {
                    return;
                }
                swiper.autoplay?.start?.()
            }
            const thisSwiper = $(this);
            $(this).off("mouseover").on("mouseover", stop);
            $(this).find(".swiper-slide a,.swiper-slide").off("focus").on("focus", function () {
                const $item = $(this).hasClass("swiper-slide") ? $(this) : $(this).parents(".swiper-slide");
                const activeIndex = $item.attr("aria-label").split(" / ")[0];
                swiper.slideTo(activeIndex - 1, 300);
                stop();
            });
            $(this).off("mouseout").on("mouseout", start);
            $(this).find("a").on("blob", start);
            $(this).find("button").prop("disabled", false);
            $(window).off('resize.swiper').on('resize.swiper', checkSlides);
            $(window).trigger("resize.swiper");
            swiper.update();
        }
    });

    function stopSwiperModalMedia(swiperInstance) {
        if (!swiperInstance || !swiperInstance.wrapperEl) return;

        var $wrapper = $(swiperInstance.wrapperEl);

        // 停止 HTML5 video
        $wrapper.find('video').each(function () {
            try {
                this.pause();
                this.currentTime = 0;
            } catch (_) { }
        });

        // 停止 iframe（YT / FB）
        $wrapper.find('iframe').each(function () {
            var $iframe = $(this);
            var src = $iframe.attr('src') || $iframe.data('src') || '';

            // 最保險：直接清空 src
            if (src) {
                $iframe.data('src', src);
                $iframe.attr('src', '');
            }
        });

        // 停掉 swiper autoplay
        if (swiperInstance.autoplay && typeof swiperInstance.autoplay.stop === 'function') {
            swiperInstance.autoplay.stop();
        }
    }

    $(".one_swiper").each(function () {
        var $self = $(this);
        if (!!!$self.data("isInit")) {
            $self.find('video').each(function () {
                var $video = $(this);
                if ($video.attr('controls')) {
                    $video.removeAttr('controls');
                    $video.prop('muted', true);
                    $video.prop('playsinline', true);
                }
            });
            if (typeof ($self.attr("id")) == "undefined") $self.attr("id", `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`)
            var Id = "#" + $self.attr("id") + " > .swiper";
            const $template = $(Id).find(".swiper-slide").parents(".templatecontent,.template_slide");
            if ($(Id).find(".swiper-slide").length == 1 && $template.length > 0) return false;
            const canNext = $template.length === 0 ? $(Id).find(".swiper-slide").length > 1 : $(Id).find(".swiper-slide").length > 2;
            var effect = $self.data("effect");
            var speed = $self.data("effect-speed");
            if (typeof effect === 'undefined' || effect === false) effect = "slide";
            if (typeof speed === 'undefined' || speed === false) speed = 300;
            else speed = parseInt(speed);
            var autoplay = (obj.autoplay || (obj.autoplay !== false && $self.data("autoplay") === true)) ? canNext : false;
            let siwerTimer;
            var selfConfig = Object.assign({}, config, {
                pagination: {
                    el: "#" + $self.attr("id") + " .swiper_pagination",
                    clickable: true,
                }, on: {
                    slideChangeTransitionStart: function () {
                        // 暫停所有 video
                        var videos = $(swiper.wrapperEl).find('video');
                        videos.each(function () {
                            this.pause();
                        });

                        // 暫停所有 iframe
                        var iframes = $(swiper.wrapperEl).find('iframe');
                        iframes.each(function () {
                            var $iframe = $(this);
                            if ($iframe.attr('src')) {
                                let src = $iframe.attr('src');
                                if ($iframe.data("start_time") && src.includes("youtube") && src.includes("autoplay") && !src.includes("start="))
                                    src += `&start=${$iframe.data("start_time")}`; //如果有設定開始時間，則加上參數
                                $iframe.data('src', src);
                                $iframe.attr('src', '');
                            }
                        });
                    },
                    slideChangeTransitionEnd: function () {
                        var activeSlide = $(swiper.wrapperEl).find('.swiper-slide').eq(swiper.activeIndex);
                        var $video = $(activeSlide).find('video');
                        var $iframe = activeSlide.find('iframe');
                        var keepTime = $(activeSlide).data("keep_time") || 0;
                        clearTimeout(siwerTimer);
                        if (autoplay) swiper.autoplay.start();
                        if (keepTime) {
                            if (autoplay) {
                                swiper.autoplay.stop();
                                siwerTimer = setTimeout(() => {
                                    swiper.autoplay.start();
                                }, keepTime)
                            }
                        } else {
                            if ($video.length > 0) {
                                var videoEl = $video.get(0);
                                function getVideoDuration(videoEl) {
                                    return new Promise((resolve) => {
                                        if (videoEl.readyState >= 1 && !isNaN(videoEl.duration)) {
                                            resolve(videoEl.duration);
                                        } else {
                                            videoEl.addEventListener("loadedmetadata", function onLoaded() {
                                                videoEl.removeEventListener("loadedmetadata", onLoaded);
                                                resolve(videoEl.duration);
                                            });
                                        }
                                    });
                                }
                                var startTime = parseFloat($video.data('starttime')) || 0;
                                videoEl.currentTime = startTime;
                                videoEl.play();
                                if (autoplay) {
                                    swiper.autoplay.stop();
                                    getVideoDuration(videoEl).then((duration) => {
                                        const totalDuration = (duration - startTime) * 1000;
                                        siwerTimer = setTimeout(() => {
                                            swiper.autoplay.start();
                                        }, totalDuration);
                                    });
                                }
                            } else if ($iframe.length > 0 && $iframe.data('src')) {
                                $iframe.attr('src', $iframe.data('src'));
                            }
                        }
                    }
                },
                navigation: {
                    nextEl: "#" + $self.attr("id") + " .swiper_button_next",
                    prevEl: "#" + $self.attr("id") + " .swiper_button_prev",
                },
                effect: effect,
                speed: speed
            }, autoplay ? {
                autoplay: {
                    delay: 5000,
                    disableOnInteraction: false,
                },
                loop: true
            } : {});
            var swiper = new Swiper(Id, selfConfig);
            selfConfig.on.slideChangeTransitionEnd.call(swiper);
            $self.data("isInit", true)
            $self.swiperBindEven(swiper);
        }
    });
    // 單欄輪播 + 六欄縮圖
    $(".one_swiper_thumbs").each(function () {
        var $self = $(this);

        if (!!!$self.data("isInit")) {

            if (typeof ($self.attr("id")) == "undefined") {
                $self.attr(
                    "id",
                    `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`
                );
            }

            const selfId = $self.attr("id");

            // 主 Swiper，只抓直接的主 swiper，避免抓到 six_thumbs
            var Id = `#${selfId} > .swiper`;

            // 第一次初始化時才清空縮圖
            $self.find(".six_thumbs > .swiper-wrapper").empty();

            const canNext = $(Id).find(".swiper-slide").length >= 2;

            var effect = $self.data("effect");
            var speed = $self.data("effect-speed");

            if (typeof effect === "undefined" || effect === false) {
                effect = "slide";
            }

            if (typeof speed === "undefined" || speed === false) {
                speed = 300;
            } else {
                speed = parseInt(speed);
            }

            var autoplay = (obj.autoplay || (obj.autoplay !== false && $self.data("autoplay") === true)) ? canNext : false;

            // 先取得主輪播圖片
            const $images = [];
            const $alts = [];
            const $class = [];

            $(Id).find(".swiper-slide img, .swiper-slide iframe, .swiper-slide video").each(function () {
                const $slide = $(this).closest(".swiper-slide");
                const isMedia = $(this).is("iframe, video");

                // 影片 slide 只用影片封面當縮圖，避免一張 slide 產生多張縮圖、與主輪播順序錯開
                if (!isMedia && $slide.find("iframe, video").length > 0) return;

                $images.push(isMedia ? getSlideMediaPoster(this) : $(this).attr("src"));
                $alts.push($(this).attr(isMedia ? "title" : "alt") || "");

                if ($slide.hasClass("backstageType")) {
                    $class.push("backstageType");
                } else {
                    $class.push("");
                }
            });

            // 建立縮圖 Swiper
            var swiperThumbs = new Swiper(
                `#${selfId} .six_thumbs`,
                {
                    spaceBetween: 10,
                    slidesPerView: 6,
                    freeMode: true,
                    watchSlidesProgress: true,
                }
            );

            // 自動建立縮圖
            if (!$self.hasClass("selfThumbs")) {

                if ($images.length > 1) {

                    for (let i = 0; i < $images.length; i++) {

                        const newSlide =
                            `<div class="swiper-slide ${$class[i]}">
                            <img src="${$images[i]}" alt="${$alts[i]}" />
                        </div>`;

                        swiperThumbs.appendSlide(newSlide);
                    }

                    swiperThumbs.update();
                }
            }

            var selfConfig = Object.assign({}, config, {
                pagination: {
                    el: `#${selfId} .swiper_pagination`,
                    clickable: true,
                },

                thumbs: {
                    swiper: swiperThumbs,
                },

                navigation: {
                    nextEl: `#${selfId} .swiper_button_next`,
                    prevEl: `#${selfId} .swiper_button_prev`,
                },

                effect: effect,
                speed: speed

            }, autoplay ? {
                autoplay: {
                    delay: 5000,
                    disableOnInteraction: false,
                },
                loop: true
            } : {});

            if (!canNext) {
                $(`#${selfId}`)
                    .find(".swiper_button_next,.swiper_button_prev")
                    .remove();
            }

            var swiper = new Swiper(Id, selfConfig);

            $self.data("isInit", true);

            if (autoplay && swiper.slides.length - 2 > 1) {
                $self.swiperBindEven(swiper);
            }

            if (autoplay) {
                PauseOnMouseEnter(swiper, $(Id));
            }
        }
    });
    $(".two_swiper").each(function () {
        var $self = $(this);
        if (!!!$self.data("isInit")) {
            if (typeof ($self.attr("id")) == "undefined") $self.attr("id", `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`)
            var Id = "#" + $self.attr("id") + " > .swiper"
            const $template = $(Id).find(".swiper-slide").parents(".templatecontent,.template_slide");
            const length = $template.length === 0 ? $(Id).find(".swiper-slide").length : $(Id).find(".swiper-slide").length - 1;
            const canNext = length > 2;
            var autoplay = obj.autoplay ? canNext : false;
            var selfConfig = Object.assign({}, config, {
                pagination: {
                    el: "#" + $self.attr("id") + " .swiper_pagination",
                    clickable: true,
                    renderBullet: function (index, className) {
                        if ($self.has(".swiper_pagination_water").length) {
                            return '<span class="' + className + ' material-symbols-outlined ms-3">water_drop</span>';
                        } else {
                            return '<span class="' + className + '"></span>';
                        }
                    },
                },
                navigation: {
                    nextEl: "#" + $self.attr("id") + " .swiper_button_next",
                    prevEl: "#" + $self.attr("id") + " .swiper_button_prev"
                }, breakpoints: {
                    400: {
                        slidesPerView: 1,
                    },
                    1024: {
                        slidesPerView: 2,
                    }
                }
            }, autoplay ? {
                autoplay: {
                    delay: 5000,
                    disableOnInteraction: false,
                },
                loop: true
            } : {});
            if (!canNext && length > 0) {
                $(`#${$self.attr("id")}`).find(".swiper_button_next,.swiper_button_prev").addClass("d-none");
            } else {
                $(`#${$self.attr("id")}`).find(".swiper_button_next,.swiper_button_prev").removeClass("d-none");
            }
            var swiper = new Swiper(Id, selfConfig);
            $self.data("isInit", true)
            obj.autoplay && $self.swiperBindEven(swiper);
            $self.prepend($("#" + $self.attr("id") + " .swiper_button_prev"));
        }
    });
    $(".three_swiper").each(function () {
        var $self = $(this);
        if (!!!$self.data("isInit")) {
            if (typeof ($self.attr("id")) == "undefined") $self.attr("id", `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`)
            var Id = "#" + $self.attr("id") + " > .swiper";
            var selfConfig = Object.assign({}, config, {
                pagination: {
                    el: "#" + $self.attr("id") + " .swiper-pagination",
                    clickable: true,
                },
                navigation: {
                    nextEl: "#" + $self.attr("id") + " .swiper_button_next",
                    prevEl: "#" + $self.attr("id") + " .swiper_button_prev",
                }, breakpoints: {
                    375: {
                        slidesPerView: 1,
                    },
                    576: {
                        slidesPerView: 2,
                    },
                    992: {
                        slidesPerView: 3,
                    }
                }
            }, obj.autoplay ? {
                autoplay: {
                    delay: 5000,
                    disableOnInteraction: false,
                },
                loop: true
            } : {});
            var swiper = new Swiper(Id, selfConfig);
            $self.data("isInit", true)
            obj.autoplay && $self.swiperBindEven(swiper);
            $self.prepend($("#" + $self.attr("id") + " .swiper_button_prev"));
        }
    });
    $(".four_swiper").each(function () {
        var $self = $(this);
        if (!!!$self.data("isInit")) {
            if (typeof ($self.attr("id")) == "undefined") $self.attr("id", `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`)
            var Id = "#" + $self.attr("id") + " > .swiper";
            const $swiper = $(Id);
            const freeModeAttr = $swiper.data('freeMode');
            const speedAttr = $swiper.data('speed');
            const delayAttr = $swiper.data('delay');
            const freeMode = freeModeAttr === undefined ? false : freeModeAttr;
            const speed = Number.isFinite(parseInt(speedAttr)) ? parseInt(speedAttr) : 300;
            const delay = (delayAttr === undefined ? 5000 : parseInt(delayAttr));

            var selfConfig = Object.assign({}, config, {
                speed: speed,
                pagination: {
                    el: "#" + $self.attr("id") + " .swiper-pagination",
                    clickable: true,
                },
                navigation: {
                    nextEl: "#" + $self.attr("id") + " .swiper_button_next",
                    prevEl: "#" + $self.attr("id") + " .swiper_button_prev",
                }, breakpoints: {
                    375: {
                        slidesPerView: 1,
                    },
                    576: {
                        slidesPerView: 3,
                    },
                    992: {
                        slidesPerView: 4,
                    }
                }
            }, obj.autoplay ? {
                autoplay: {
                    delay: delay,
                    disableOnInteraction: false,
                },
                loop: true
            } : {}, freeMode ? {
                freeMode: {
                    enabled: true,
                    momentum: false,
                    sticky: false,
                }
            } : {});
            var swiper = new Swiper(Id, selfConfig);
            $self.data("isInit", true)
            obj.autoplay && $self.swiperBindEven(swiper);
            $self.prepend($("#" + $self.attr("id") + " .swiper_button_prev"));
        }
    });
    $(".five_swiper").each(function () {
        var $self = $(this);
        if (!!!$self.data("isInit")) {
            if (typeof ($self.attr("id")) == "undefined") $self.attr("id", `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`)
            var Id = "#" + $self.attr("id") + " > .swiper";
            var selfConfig = Object.assign({}, config, {
                pagination: {
                    el: "#" + $self.attr("id") + " .swiper_pagination",
                    clickable: true,
                },
                scrollbar: {
                    el: '.swiper-scrollbar',
                    draggable: true,
                },
                navigation: {
                    nextEl: "#" + $self.attr("id") + " .swiper_button_next",
                    prevEl: "#" + $self.attr("id") + " .swiper_button_prev",
                }, breakpoints: {
                    320: {
                        slidesPerView: 2,
                    },
                    375: {
                        slidesPerView: 2,
                    },
                    576: {
                        slidesPerView: 3,
                    },
                    769: {
                        slidesPerView: 4,
                    },
                    1024: {
                        slidesPerView: 5,
                    }
                }
            }, obj.autoplay ? {
                autoplay: {
                    delay: 5000,
                    disableOnInteraction: false,
                },
                loop: true
            } : {});
            var swiper = new Swiper(Id, selfConfig);
            $self.data("isInit", true)
            obj.autoplay && $self.swiperBindEven(swiper);
            $self.prepend($("#" + $self.attr("id") + " .swiper_button_prev"));
        }
    });
    $(".six_swiper").each(function () {
        var $self = $(this);
        if (!!!$self.data("isInit")) {
            if (typeof ($self.attr("id")) == "undefined") $self.attr("id", `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`)
            var Id = "#" + $self.attr("id") + " > .swiper";
            const $swiper = $(Id);
            const freeModeAttr = $swiper.data('freeMode');
            const speedAttr = $swiper.data('speed');
            const delayAttr = $swiper.data('delay');
            const freeMode = freeModeAttr === undefined ? false : freeModeAttr;
            const speed = Number.isFinite(parseInt(speedAttr)) ? parseInt(speedAttr) : 300;
            const delay = (delayAttr === undefined ? 5000 : parseInt(delayAttr));

            var selfConfig = Object.assign({}, config, {
                speed: speed,
                pagination: {
                    el: "#" + $self.attr("id") + " .swiper_pagination",
                    clickable: true,
                },
                scrollbar: {
                    el: '.swiper-scrollbar',
                    draggable: true,
                },
                navigation: {
                    nextEl: "#" + $self.attr("id") + " .swiper_button_next",
                    prevEl: "#" + $self.attr("id") + " .swiper_button_prev",
                }, breakpoints: {
                    320: {
                        slidesPerView: 2,
                    },
                    375: {
                        slidesPerView: 2,
                    },
                    576: {
                        slidesPerView: 3,
                    },
                    769: {
                        slidesPerView: 4,
                    },
                    1024: {
                        slidesPerView: 6,
                    }
                }
            }, obj.autoplay ? {
                autoplay: {
                    delay: delay,
                    disableOnInteraction: false,
                },
                loop: true
            } : {}, freeMode ? {
                freeMode: {
                    enabled: true,
                    momentum: false,
                    sticky: false,
                }
            } : {});
            var swiper = new Swiper(Id, selfConfig);
            $self.data("isInit", true)
            obj.autoplay && $self.swiperBindEven(swiper);
            $self.prepend($("#" + $self.attr("id") + " .swiper_button_prev"));
        }
    });
    if ($(".picture-category").length > 0 && $("#SwiperModal").length > 0) {
        function pushUniqueItem(items, seen, item) {
            const key = [
                item.type || "",
                item.src || "",
                item.ratio || ""
            ].join("|");

            if (seen.has(key)) return false;

            seen.add(key);
            items.push(item);
            return true;
        }
        if (!$("#SwiperModal").data("pictureSwiperInitialized")) {
            const $header_text = $("#SwiperModal .modal-header .imgalt");
            const pictureLoadingIcon = 'data:image/svg+xml,' + encodeURIComponent(
                '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><circle cx="24" cy="24" r="18" fill="none" stroke="#555" stroke-width="4"/><path d="M24 6a18 18 0 0 1 18 18" fill="none" stroke="#ddd" stroke-width="4" stroke-linecap="round"/></svg>'
            );
            const pictureLoadingStyle = `background-image: url(${pictureLoadingIcon}); background-position: center; background-repeat: no-repeat; background-size: 36px 36px;`;
            const maxConcurrentPictureImageLoads = 1;
            const pictureImageRequests = new WeakMap();
            const pictureImageQueue = [];
            let activePictureImageLoads = 0;
            let pictureImageRequestOrder = 0;
            let pictureImageQueuePaused = false;
            const prefetchedPictureSources = new Set();
            let picturePrefetchQueue = [];
            let picturePrefetchController = null;
            let picturePrefetchSource = '';
            let picturePrefetchGeneration = 0;
            async function consumePicturePrefetchResponse(response) {
                if (!response.ok) throw new Error(`Picture prefetch failed: ${response.status}`);
                if (response.body && typeof response.body.getReader === 'function') {
                    const reader = response.body.getReader();
                    while (true) {
                        const result = await reader.read();
                        if (result.done) break;
                    }
                } else {
                    await response.arrayBuffer();
                }
            }
            function drainPicturePrefetchQueue() {
                if (!reuseIosPictureImage || picturePrefetchController || picturePrefetchQueue.length === 0) return;

                const src = picturePrefetchQueue.shift();
                if (!src || prefetchedPictureSources.has(src)) {
                    drainPicturePrefetchQueue();
                    return;
                }

                const generation = picturePrefetchGeneration;
                const controller = new AbortController();
                picturePrefetchController = controller;
                picturePrefetchSource = src;
                fetch(src, {
                    method: 'GET',
                    credentials: 'same-origin',
                    cache: 'force-cache',
                    signal: controller.signal
                }).then(consumePicturePrefetchResponse).then(function () {
                    if (generation === picturePrefetchGeneration) prefetchedPictureSources.add(src);
                }).catch(function (error) {
                    if (error?.name !== 'AbortError') {
                        // Prefetch is an optional optimization; normal image loading remains the fallback.
                    }
                }).finally(function () {
                    if (picturePrefetchController === controller) {
                        picturePrefetchController = null;
                        picturePrefetchSource = '';
                    }
                    if (generation === picturePrefetchGeneration) drainPicturePrefetchQueue();
                });
            }
            function queueAdjacentPicturePrefetch(swiper, activeSource) {
                if (!reuseIosPictureImage || !$('#SwiperModal').hasClass('show')) return;
                if (activeSource) prefetchedPictureSources.add(activeSource);

                const sources = [swiper.activeIndex + 1, swiper.activeIndex - 1]
                    .map(function (index) {
                        if (index < 0 || index >= swiper.slides.length) return '';
                        return $(swiper.slides[index])
                            .find('.swiper-zoom-container[data-picture-src]')
                            .first()
                            .attr('data-picture-src') || '';
                    })
                    .filter(function (src, index, values) {
                        return src && src !== activeSource && values.indexOf(src) === index &&
                            !prefetchedPictureSources.has(src) && src !== picturePrefetchSource;
                    });

                // Replace stale queued work, but allow the current network-only prefetch to finish.
                picturePrefetchQueue = sources;
                drainPicturePrefetchQueue();
            }
            function cancelPicturePrefetch() {
                picturePrefetchGeneration++;
                picturePrefetchQueue = [];
                if (picturePrefetchController) picturePrefetchController.abort();
                picturePrefetchController = null;
                picturePrefetchSource = '';
            }
            function drainPictureImageQueue() {
                if (pictureImageQueuePaused) return;
                pictureImageQueue.sort(function (a, b) {
                    return b.priority - a.priority || a.order - b.order;
                });
                while (activePictureImageLoads < maxConcurrentPictureImageLoads && pictureImageQueue.length > 0) {
                    const request = pictureImageQueue.shift();
                    if (request.state !== 'queued' || pictureImageRequests.get(request.image) !== request) continue;

                    request.state = 'active';
                    activePictureImageLoads++;
                    request.image.addEventListener('load', request.onLoad);
                    request.image.addEventListener('error', request.onError);
                    request.image.setAttribute('src', request.src);
                }
            }
            function finishPictureImageRequest(request) {
                if (request.state !== 'active') return;
                request.image.removeEventListener('load', request.onLoad);
                request.image.removeEventListener('error', request.onError);
                request.state = 'done';
                activePictureImageLoads--;
                if (pictureImageRequests.get(request.image) === request) pictureImageRequests.delete(request.image);
                drainPictureImageQueue();
            }
            function cancelPictureImageRequest(image) {
                const request = pictureImageRequests.get(image);
                if (!request) return;

                pictureImageRequests.delete(image);
                if (request.state === 'active') {
                    image.removeEventListener('load', request.onLoad);
                    image.removeEventListener('error', request.onError);
                    request.state = 'cancelled';
                    activePictureImageLoads--;
                } else {
                    request.state = 'cancelled';
                }
                if (!pictureImageQueuePaused) drainPictureImageQueue();
            }
            function setPictureImageSource(image, src, priority, onReady) {
                const currentRequest = pictureImageRequests.get(image);
                if (src && currentRequest && currentRequest.src === src) {
                    if (onReady) currentRequest.onReady = onReady;
                    return;
                }
                if (src && !currentRequest && image.getAttribute('src') === src && image.naturalWidth > 0) {
                    if (onReady) onReady();
                    return;
                }

                const wasQueuePaused = pictureImageQueuePaused;
                pictureImageQueuePaused = true;
                cancelPictureImageRequest(image);
                image.style.opacity = '0';
                if (image.parentElement) image.parentElement.style.backgroundImage = `url(${pictureLoadingIcon})`;
                image.removeAttribute('src');
                if (!src) {
                    pictureImageQueuePaused = wasQueuePaused;
                    if (!pictureImageQueuePaused) drainPictureImageQueue();
                    return;
                }

                const request = {
                    image: image,
                    src: src,
                    priority: priority || 0,
                    order: pictureImageRequestOrder++,
                    state: 'queued',
                    onReady: onReady
                };
                request.onLoad = function () {
                    // Wait for decode as well as download so iOS never decodes several originals together.
                    if (typeof image.decode === 'function') {
                        image.decode().catch(function () { }).then(function () {
                            const completed = request.state === 'active';
                            finishPictureImageRequest(request);
                            if (completed && request.onReady) request.onReady();
                        });
                    } else {
                        const completed = request.state === 'active';
                        finishPictureImageRequest(request);
                        if (completed && request.onReady) request.onReady();
                    }
                };
                request.onError = function () {
                    finishPictureImageRequest(request);
                };
                pictureImageRequests.set(image, request);
                pictureImageQueue.push(request);
                pictureImageQueuePaused = wasQueuePaused;
                if (!pictureImageQueuePaused) drainPictureImageQueue();
            }
            function clearPictureImageQueue() {
                pictureImageQueuePaused = true;
                $('#SwiperModal img[data-src]').each(function () {
                    cancelPictureImageRequest(this);
                    this.removeAttribute('src');
                    this.style.opacity = '0';
                });
                pictureImageQueue.length = 0;
                pictureImageQueuePaused = false;
                drainPictureImageQueue();
            }
            // Hide the empty/broken image until the real image has loaded; its parent shows the loading icon.
            document.getElementById('SwiperModal').addEventListener('load', function (event) {
                const image = event.target;
                if (image.matches('img[data-src]') && image.hasAttribute('src') && image.naturalWidth > 0) {
                    image.style.opacity = '1';
                    image.parentElement.style.backgroundImage = 'none';
                }
            }, true);
            let buildingPictureSlides = false;
            function isIosDevice() {
                return /iPad|iPhone|iPod/.test(navigator.userAgent) ||
                    (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
            }
            const reuseIosPictureImage = isIosDevice();
            const useMediumPictureSource = reuseIosPictureImage ||
                window.matchMedia('(max-width: 767.98px)').matches;
            const iosPictureImage = reuseIosPictureImage ? document.createElement('img') : null;
            const iosPictureReleaseSource = 'data:image/gif;base64,R0lGODlhAQABAAD/ACwAAAAAAQABAAACADs=';
            let iosPictureImageRevision = 0;
            let iosPictureImageHasFullSource = false;
            let iosPictureImageReleasePending = false;
            let iosPictureImageReleasePromise = Promise.resolve();
            if (iosPictureImage) {
                iosPictureImage.style.opacity = '0';
                iosPictureImage.setAttribute('decoding', 'async');
            }
            function releaseIosPictureImage() {
                if (!iosPictureImage) return Promise.resolve();

                const wasQueuePaused = pictureImageQueuePaused;
                pictureImageQueuePaused = true;
                cancelPictureImageRequest(iosPictureImage);
                iosPictureImage.style.opacity = '0';
                iosPictureImage.removeAttribute('data-src');
                if (iosPictureImage.parentElement) {
                    iosPictureImage.parentElement.style.backgroundImage = 'none';
                }
                iosPictureImage.remove();

                if (!iosPictureImageHasFullSource) {
                    if (iosPictureImageReleasePending) return iosPictureImageReleasePromise;
                    iosPictureImage.removeAttribute('src');
                    pictureImageQueuePaused = wasQueuePaused;
                    if (!pictureImageQueuePaused) drainPictureImageQueue();
                    return iosPictureImageReleasePromise;
                }

                iosPictureImageHasFullSource = false;
                iosPictureImageReleasePending = true;
                iosPictureImageReleasePromise = new Promise(function (resolve) {
                    let settled = false;
                    const finish = function () {
                        if (settled) return;
                        settled = true;
                        iosPictureImage.removeEventListener('load', finish);
                        iosPictureImage.removeEventListener('error', finish);
                        iosPictureImage.removeAttribute('src');
                        iosPictureImageReleasePending = false;
                        pictureImageQueuePaused = wasQueuePaused;
                        if (!pictureImageQueuePaused) drainPictureImageQueue();
                        resolve();
                    };

                    // Removing src alone does not reliably release WebKit's decoded backing
                    // store. Replace it with a 1x1 bitmap before another large image starts.
                    iosPictureImage.addEventListener('load', finish);
                    iosPictureImage.addEventListener('error', finish);
                    iosPictureImage.setAttribute('src', iosPictureReleaseSource);
                    setTimeout(finish, 250);
                });
                return iosPictureImageReleasePromise;
            }
            const $sourcePictureImages = $('.picture-category img').filter(function () {
                return $(this).closest('.swiper-thumbs').length === 0
                    && $(this).closest('.imageList.layout-masonry').length === 0;
            });
            const $sourcePictureContainers = $sourcePictureImages.closest('.picture-category');
            const sourcePictureLazyImages = window.Coker.LazyImage.create($sourcePictureImages, {
                rootMargin: '100px 0px',
                unloadOnExit: true,
                unloadOnPause: true,
                fadeDuration: 250
            });
            function resumeSourcePictureImages() {
                $sourcePictureContainers.css('visibility', '');
                sourcePictureLazyImages.resume();
            }
            function pauseSourcePictureImages() {
                sourcePictureLazyImages.pause();
                $sourcePictureContainers.css('visibility', 'hidden');
            }
            resumeSourcePictureImages();
            function loadPictureImages(swiper) {
                if (buildingPictureSlides || !$('#SwiperModal').hasClass('show')) return;
                // Only the active original is decoded. The next slide is requested as soon as Swiper changes index.
                if (reuseIosPictureImage) {
                    const $activeContainer = $(swiper.slides[swiper.activeIndex]).find('.swiper-zoom-container[data-picture-src]').first();
                    if ($activeContainer.length > 0) {
                        const src = $activeContainer.attr('data-picture-src');
                        $activeContainer[0].style.backgroundImage = `url(${pictureLoadingIcon})`;
                        $activeContainer[0].style.backgroundPosition = 'center';
                        $activeContainer[0].style.backgroundRepeat = 'no-repeat';
                        $activeContainer[0].style.backgroundSize = '36px 36px';
                        if (iosPictureImage.parentElement === $activeContainer[0] &&
                            iosPictureImage.getAttribute('data-src') === src) {
                            setPictureImageSource(iosPictureImage, src, 100, function () {
                                queueAdjacentPicturePrefetch(swiper, src);
                            });
                            return;
                        }

                        const revision = ++iosPictureImageRevision;
                        releaseIosPictureImage().then(function () {
                            // Do not move a decoded image between transformed Swiper slides. Give
                            // WebKit two paint frames to discard the old compositing layer first.
                            requestAnimationFrame(function () {
                                requestAnimationFrame(function () {
                                    if (revision !== iosPictureImageRevision ||
                                        !$('#SwiperModal').hasClass('show') ||
                                        swiper.slides[swiper.activeIndex] !== $activeContainer.closest('.swiper-slide')[0]) return;

                                    iosPictureImage.setAttribute('data-src', src);
                                    iosPictureImage.setAttribute('alt', $activeContainer.attr('data-picture-alt') || '');
                                    $activeContainer[0].appendChild(iosPictureImage);
                                    iosPictureImageHasFullSource = true;
                                    setPictureImageSource(iosPictureImage, src, 100, function () {
                                        queueAdjacentPicturePrefetch(swiper, src);
                                    });
                                });
                            });
                        });
                    } else {
                        iosPictureImageRevision++;
                        releaseIosPictureImage();
                    }
                } else {
                    $(swiper.slides).each(function (index) {
                        $(this).find('img[data-src]').each(function () {
                            const distance = Math.abs(index - swiper.activeIndex);
                            if (distance === 0) {
                                setPictureImageSource(this, this.getAttribute('data-src'), 100);
                            } else {
                                setPictureImageSource(this, null);
                            }
                        });
                    });
                }
            }
            // Only visible thumbnails request images; fixed image width keeps slide measurements stable.
            const thumbnailObserver = new IntersectionObserver(function (entries) {
                entries.forEach(function (entry) {
                    const image = entry.target;
                    if (entry.isIntersecting && $('#SwiperModal').hasClass('show')) {
                        setPictureImageSource(image, image.getAttribute('data-src'), 10);
                    } else {
                        setPictureImageSource(image, null);
                    }
                });
            }, { root: document.getElementById('pictureSwiperThumbs'), rootMargin: '0px 200px' });
            $header_text.text("");
            function sizePictureThumbnails(swiper) {
                const height = swiper.wrapperEl.clientHeight;
                if (!height) return;
                $(swiper.wrapperEl).children('.swiper-slide').each(function () {
                    const ratio = Number(this.getAttribute('data-thumbnail-ratio')) || 1.5;
                    this.style.setProperty('width', (height * ratio) + 'px', 'important');
                });
            }
            // Geometry is reserved before loading. Swiper's auto-width load update would
            // unnecessarily reposition the strip and retrigger the visibility observer.
            document.getElementById('pictureSwiperThumbs').addEventListener('load', function (event) {
                if (event.target.matches('img[data-src]')) event.stopImmediatePropagation();
            }, false);
            let pictureSwiperThumbsOptions = {
                spaceBetween: 10,
                slidesPerView: 'auto',
                freeMode: true,
                centeredSlides: false,
                centeredSlidesBounds: false,
                watchSlidesProgress: true,
                watchOverflow: true,
                on: {
                    beforeResize: function () { sizePictureThumbnails(this); }
                }
            };
            let pictureSwiperThumbs = new Swiper("#pictureSwiperThumbs", pictureSwiperThumbsOptions);
            // 縮圖載入後依實際尺寸修正比例（建立時可能只拿到 LazyImage 佔位圖 160x90 的比例）
            document.getElementById('pictureSwiperThumbs').addEventListener('load', function (event) {
                const image = event.target;
                if (!image.matches('img[data-src]') || !image.naturalWidth || !image.naturalHeight) return;
                const slide = image.closest('.swiper-slide');
                const ratio = image.naturalWidth / image.naturalHeight;
                if (!slide || Math.abs(ratio - Number(slide.getAttribute('data-thumbnail-ratio'))) < 0.01) return;
                slide.setAttribute('data-thumbnail-ratio', ratio);
                sizePictureThumbnails(pictureSwiperThumbs);
                pictureSwiperThumbs.update();
            }, true);
            function revealPictureThumbnails(swiper, speed) {
                if (buildingPictureSlides || !$('#SwiperModal').hasClass('show')) return;
                const thumbs = pictureSwiperThumbs;
                const index = swiper.activeIndex;
                const width = thumbs.size;
                if (!width || !thumbs.slides[index]) return;
                // Center the selected thumbnail using its actual width; clamp at either end.
                const target = thumbs.slidesGrid[index] + thumbs.slidesSizesGrid[index] / 2 - width / 2;
                const translate = Math.max(thumbs.maxTranslate(), Math.min(thumbs.minTranslate(), -target));
                const currentTranslate = thumbs.rtlTranslate ? -thumbs.translate : thumbs.translate;
                if (Math.abs(translate - currentTranslate) < 1) return;
                thumbs.translateTo(translate, speed, true, true);
                thumbs.updateActiveIndex();
                thumbs.updateSlidesClasses();
            }
            let pictureSwiperOptions = {
                centeredSlides: true,
                spaceBetween: 10,
                loop: false,
                loopAdditionalSlides: 0,
                zoom: { maxRatio: 5 },
                navigation: {
                    nextEl: "#pictureSwiper .swiper-button-next",
                    prevEl: "#pictureSwiper .swiper-button-prev",
                },
                pagination: {
                    el: "#pictureSwiper .swiper-pagination",
                },
                autoplay: {
                    delay: 5000,
                    disableOnInteraction: false,
                }, on: {
                    zoomChange: function (swiper, scale) {
                        if (scale > 1.01) {
                            swiper.autoplay.stop();
                        } else if ($('#SwiperModal').hasClass('show') && swiper.slides.length > 1) {
                            swiper.autoplay.start();
                        }
                    },
                    slideChange: function () {
                        if (buildingPictureSlides) return;
                        if (!reuseIosPictureImage) loadPictureImages(this);
                        var activeSlide = $(this.slides[this.activeIndex]);
                        const activeTitle = reuseIosPictureImage
                            ? activeSlide.find('[data-picture-alt]').attr('data-picture-alt')
                            : activeSlide.find("img").attr("alt");
                        // 影片 slide 沒有 img，標題改取對應縮圖的 alt，避免停留在前一張的標題
                        $header_text.text(activeTitle || $(pictureSwiperThumbs.slides[this.activeIndex]).find("img").attr("alt") || "");
                    },
                    slideChangeTransitionStart: function () {
                        if (buildingPictureSlides) return;
                        if (reuseIosPictureImage) {
                            iosPictureImageRevision++;
                            releaseIosPictureImage();
                        }
                        revealPictureThumbnails(this, this.params.speed);
                        // 暫停所有 video
                        var videos = $(this.wrapperEl).find('video');
                        videos.each(function () {
                            this.pause();
                        });

                        // 暫停所有 iframe
                        var iframes = $(this.wrapperEl).find('iframe');
                        iframes.each(function () {
                            var $iframe = $(this);
                            if ($iframe.attr('src')) {
                                $iframe.data('src', $iframe.attr('src'));
                                $iframe.attr('src', '');
                            }
                        });
                    },
                    slideChangeTransitionEnd: function () {
                        if (buildingPictureSlides || !$('#SwiperModal').hasClass('show')) return;
                        if (reuseIosPictureImage) loadPictureImages(this);
                        // 恢復當前 slide iframe
                        var activeSlide = $(this.slides[this.activeIndex]);
                        var $video = $(activeSlide).find('video');
                        var $iframe = activeSlide.find('iframe');

                        if ($video.length > 0) {
                            var startTime = parseFloat($video.data('starttime')) || 0;
                            $video[0].currentTime = startTime;
                            $video[0].play();
                        } else if ($iframe.length > 0 && $iframe.data('src')) {
                            $iframe.attr('src', $iframe.data('src'));
                        }
                    }
                }
            };
            pictureSwiperOptions.thumbs = { swiper: pictureSwiperThumbs };
            let pictureSwiper = new Swiper("#pictureSwiper", pictureSwiperOptions);
            let pictureModalOpening = false;
            pictureSwiper.autoplay.stop();
            function restoreActivePictureSwiperMedia(index) {
                var activeSlide = $(pictureSwiper.wrapperEl).find('.swiper-slide').eq(index);
                var $video = activeSlide.find('video');
                var $iframe = activeSlide.find('iframe');
                if ($video.length > 0) {
                    var startTime = parseFloat($video.data('starttime')) || 0;
                    $video[0].currentTime = startTime;
                    $video[0].play();
                } else if ($iframe.length > 0 && $iframe.data('src') && !$iframe.attr('src')) {
                    $iframe.attr('src', $iframe.data('src'));
                }
            }
            $(".picture-category a").attr("href", "#SwiperModal").off("click.pictureSwiper").on("click.pictureSwiper", function (event) {
                // Cancel navigation even if slide construction fails before returning false.
                event.preventDefault();
                event.stopPropagation();
                if (buildingPictureSlides || pictureModalOpening || $('#SwiperModal').hasClass('show')) return false;
                pictureModalOpening = true;
                buildingPictureSlides = true;
                stopSwiperModalMedia(pictureSwiper);
                thumbnailObserver.disconnect();
                clearPictureImageQueue();
                cancelPicturePrefetch();
                pictureSwiper.removeAllSlides();
                pictureSwiperThumbs.removeAllSlides();
                const self = this;
                var $self = $(this).parents(".picture-category");
                var index = $self.find("a").index(this);
                var $items = [];
                var $images = [];
                var seenItems = new Set();
                var clickedIndex = -1;
                $self.find(".templatecontent img,.swiper-slide img,.swiper-slide iframe,.swiper-slide video").filter(function () {
                    // 樣板圖片在伺服器輸出時已拿掉 src（改成 data-tpl-src），不放進燈箱。
                    return $(this).closest('.swiper-thumbs').length === 0 && !this.hasAttribute("data-tpl-src");
                }).each(function () {
                    var obj = {};
                    var $a = $(this).parents("a");
                    var link = $a.data("link") || "";
                    const isIframe = $(this).is("iframe");
                    const isMedia = isIframe || $(this).is("video");
                    // 新版輪播編輯器的影片直接輸出 iframe／video，沒有外層 <a data-link>
                    var ratio = isMedia ? ($(this).data("ratio") || "16x9") : ($a.data("ratio") || "9x16");
                    var start_time = (isMedia ? $(this).data("start_time") : $a.data("start_time")) || 0;
                    var keep_time = $(this).data("keep_time") || 5;
                    keep_time = keep_time * 1000;
                    obj['src'] = isMedia
                        ? getSlideMediaPoster(this)
                        : (sourcePictureLazyImages.getSource(this) || $(this).attr("src"));
                    obj['fullSrc'] = $a.attr('data-full-src') || obj['src'];
                    obj['mediumSrc'] = $a.attr('data-medium-src') || '';
                    obj['alt'] = $(this).attr(isMedia ? "title" : "alt") || "";
                    const isRealImageLoaded = $(this).attr("src") === obj['src'] && this.naturalWidth > 0;
                    const imageWidth = isRealImageLoaded ? this.naturalWidth : Number($(this).attr('width'));
                    const imageHeight = isRealImageLoaded ? this.naturalHeight : Number($(this).attr('height'));
                    obj['thumbnailRatio'] = isMedia ? 16 / 9 : imageWidth > 0 && imageHeight > 0 ? imageWidth / imageHeight : 1.5;

                    let item = null;
                    if (isMedia) {
                        const mediaSrc = getSlideMediaSource(this);
                        if (!mediaSrc) return;
                        item = { type: isIframe ? "iframe" : "video", src: mediaSrc, ratio: ratio, startTime: start_time, keepTime: keep_time };
                    }
                    else if (link.startsWith("https://www.youtube.com") || link.startsWith("https://www.facebook.com")) item = { type: "iframe", src: link, ratio: ratio, startTime: start_time, keepTime: keep_time };
                    else if (isVideoFile(link)) item = { type: "video", src: link, ratio: ratio, startTime: start_time, keepTime: keep_time };
                    else item = {
                        type: "image",
                        // Mobile devices prefer the optional 1600px rendition. Older content and
                        // source images that are already small fall back to the large image, then
                        // the 640px list image. Desktop continues to prefer the large image.
                        src: useMediumPictureSource
                            ? (obj['mediumSrc'] || obj['fullSrc'] || obj['src'])
                            : (obj['fullSrc'] || obj['mediumSrc'] || obj['src']),
                        keepTime: keep_time,
                        alt: obj['alt']
                    };
                    const isNewItem = pushUniqueItem($items, seenItems, item);
                    if ($a.get(0) === self) {
                        clickedIndex = $items.findIndex(function (candidate) {
                            return candidate.type === item.type && candidate.src === item.src && candidate.ratio === item.ratio;
                        });
                    }
                    if (isNewItem) {
                        $images.push(obj);
                    }
                });
                if (!$items.length) {
                    pictureModalOpening = false;
                    buildingPictureSlides = false;
                    return false;
                }
                index = clickedIndex >= 0 ? clickedIndex : Math.min(Math.max(index, 0), $items.length - 1);
                $header_text.text($images[index]['alt']);
                const slides = [];
                const thumbnailSlides = [];

                for (let i = 0; i < $items.length; i++) {
                    var item = $items[i];
                    var newSlide = "";
                    var newSlideThumbs = "";
                    if (item.type === "image") {
                        if (reuseIosPictureImage) {
                            newSlide = `<div class="swiper-slide" data-swiper-autoplay="${item.keepTime}">
                                <div class="swiper-zoom-container" data-picture-src="${item.src}" data-picture-alt="${item.alt}"></div>
                            </div>`;
                        } else {
                            newSlide = `<div class="swiper-slide" data-swiper-autoplay="${item.keepTime}">
                                <div class="swiper-zoom-container" style="${pictureLoadingStyle}">
                                    <img data-src="${item.src}" style="opacity: 0;" alt="${item.alt}" decoding="async" />
                                </div>
                            </div>`;
                        }
                    } else if (item.type === "video") {
                        newSlide = `<div class="swiper-slide" data-swiper-autoplay="${item.keepTime}">
                            <div class="video-content video-${item.ratio}">
                                <video controls preload="none" poster="${$images[i].src}" data-startTime="${item.startTime}">
                                    <source src="${item.src}" type="video/mp4">
                                    Your browser does not support the video tag.
                                </video>
                            </div>
                        </div>`;
                    } else if (item.type === "iframe") {
                        newSlide = `<div class="swiper-slide" data-swiper-autoplay="${item.keepTime}">
                            <div class="video-content video-${item.ratio}">
                                <iframe data-src="${item.src}" frameborder="0" allowfullscreen allow="autoplay; encrypted-media"></iframe>
                            </div>
                        </div>`;
                    }
                    newSlideThumbs = `<div class="swiper-slide align-content-center" data-thumbnail-ratio="${$images[i].thumbnailRatio}" style="width: 100px !important; flex-shrink: 0; ${pictureLoadingStyle}"><img data-src="${$images[i].src}" style="opacity: 0; display: block; width: 100%; height: 100%; object-fit: contain;" decoding="async" data-keepTime="${item.keepTime}" alt="${$images[i].alt}" /></div>`;
                    slides.push(newSlide);
                    thumbnailSlides.push(newSlideThumbs);
                }
                $('#pictureSwiper').css('height', '');
                $('#pictureSwiperThumbs').show();
                pictureSwiperThumbs.appendSlide(thumbnailSlides);
                pictureSwiper.appendSlide(slides);
                buildingPictureSlides = false;
                pictureSwiper.autoplay.stop();

                $('#SwiperModal').off("shown.bs.modal.pictureSwiper").on("shown.bs.modal.pictureSwiper", function () {
                    pictureModalOpening = false;
                    // Updates can emit slideChange before the clicked slide is selected.
                    // Do not request images for that temporary active index.
                    buildingPictureSlides = true;
                    sizePictureThumbnails(pictureSwiperThumbs);
                    pictureSwiperThumbs.update();
                    pictureSwiper.update();
                    pictureSwiper.slideTo(index, 0, false);
                    pictureSwiperThumbs.slideTo(index, 0, false);
                    pictureSwiper.thumbs.update();
                    buildingPictureSlides = false;
                    revealPictureThumbnails(pictureSwiper, 0);
                    loadPictureImages(pictureSwiper);
                    $(pictureSwiperThumbs.wrapperEl).find('img[data-src]').each(function () {
                        thumbnailObserver.observe(this);
                    });
                    restoreActivePictureSwiperMedia(index);
                    if ($items.length > 1) pictureSwiper.autoplay.start();
                });
                $('#SwiperModal').off("hide.bs.modal.pictureSwiper").on("hide.bs.modal.pictureSwiper", function () {
                    stopSwiperModalMedia(pictureSwiper);
                    cancelPicturePrefetch();
                    if (reuseIosPictureImage) {
                        iosPictureImageRevision++;
                        releaseIosPictureImage();
                    }
                    clearPictureImageQueue();
                    document.activeElement.blur();
                });
                $('#SwiperModal').off("hidden.bs.modal.pictureSwiper").on("hidden.bs.modal.pictureSwiper", function () {
                    pictureModalOpening = false;
                    stopSwiperModalMedia(pictureSwiper);
                    thumbnailObserver.disconnect();
                    clearPictureImageQueue();
                    buildingPictureSlides = true;
                    pictureSwiper.removeAllSlides();
                    pictureSwiperThumbs.removeAllSlides();
                    buildingPictureSlides = false;
                    $header_text.text('');
                    $('#SwiperModal').addClass('fade');
                    resumeSourcePictureImages();
                    self.focus();
                });
                pauseSourcePictureImages();
                if (isIosDevice()) {
                    // Avoid compositing the already image-heavy page and the fading modal in the same frame.
                    $('#SwiperModal').removeClass('fade');
                    requestAnimationFrame(function () {
                        requestAnimationFrame(function () {
                            setTimeout(function () {
                                $('#SwiperModal').modal('show');
                            }, 50);
                        });
                    });
                } else {
                    $('#SwiperModal').modal('show');
                }
                return false;
            });
            $('#pictureSwiper').off('mouseenter.pictureSwiper mouseleave.pictureSwiper')
                .on('mouseenter.pictureSwiper', function () { pictureSwiper.autoplay.stop(); })
                .on('mouseleave.pictureSwiper', function () {
                    if ($('#SwiperModal').hasClass('show') && pictureSwiper.slides.length > 1) pictureSwiper.autoplay.start();
                });
            $("#SwiperModal").data("pictureSwiperInitialized", true);
        }
    }
    $(".three_two_grid_swiper").each(function () {
        var $self = $(this);
        if (!!!$self.data("isInit")) {
            if (typeof ($self.attr("id")) == "undefined") $self.attr("id", `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`)
            var Id = "#" + $self.attr("id") + " > .swiper"
            const $template = $(Id).find(".swiper-slide").parents(".templatecontent,.template_slide");
            const length = $template.length === 0 ? $(Id).find(".swiper-slide").length : $(Id).find(".swiper-slide").length - 1;
            const canNext = length > 6;
            var autoplay = obj.autoplay ? canNext : false;
            const selfConfig = Object.assign({}, config, {
                breakpoints: {
                    375: {
                        slidesPerView: 1,
                        grid: { rows: 1, fill: "row" },
                    },
                    576: {
                        slidesPerView: 2,
                        grid: { rows: 1, fill: "row" },
                    },
                    992: {
                        slidesPerView: 3,
                        grid: { rows: 2, fill: "column" },
                    },
                },
                pagination: {
                    el: "#" + $self.attr("id") + " .swiper-pagination",
                    clickable: true,
                },
                navigation: {
                    nextEl: "#" + $self.attr("id") + " .swiper_button_next",
                    prevEl: "#" + $self.attr("id") + " .swiper_button_prev",
                },
            }, obj.autoplay ? {
                autoplay: {
                    delay: 5000,
                    disableOnInteraction: false,
                },
                loop: true
            } : {});
            if (!canNext && length > 0) {
                $(`#${$self.attr("id")}`).find(".swiper_button_next,.swiper_button_prev").addClass("d-none");
            } else {
                $(`#${$self.attr("id")}`).find(".swiper_button_next,.swiper_button_prev").removeClass("d-none");
            }
            var swiper = new Swiper(Id, selfConfig);
            $self.data("isInit", true)
            autoplay && $self.swiperBindEven(swiper);
            $self.prepend($("#" + $self.attr("id") + " .swiper_button_prev"));
        }
    });

    $(".vertical_swiper_thumbs").each(function () {
        var $self = $(this);
        if (!!!$self.data("isInit")) {
            if (typeof ($self.attr("id")) == "undefined") $self.attr("id", `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`)
            const rootId = "#" + $self.attr("id");
            const mainId = rootId + " > .swiper_thumbs";
            const thumbsId = rootId + " > .float > .swiper";
            const desktopSlidesPerView = 3;
            const $thumbnailWrapper = $(thumbsId).children(".swiper-wrapper");
            $thumbnailWrapper
                .children('[data-coker-runtime-clone="true"]')
                .remove();
            const $mainSlides = $(mainId)
                .children(".swiper-wrapper")
                .children(".swiper-slide")
                .not(".templatecontent,.template_slide");
            let $thumbnailSlides = $(thumbsId)
                .children(".swiper-wrapper")
                .children(".swiper-slide")
                .not(".templatecontent,.template_slide");

            const getSlideIdentity = function ($slide, isThumbnail) {
                const slideId = $slide.attr("data-coker-slide-id");
                if (slideId) return "id:" + slideId;

                const $image = isThumbnail
                    ? $slide.find("img.original").first()
                    : $slide.find(".image img").not(".mask").first();
                const src = String($image.attr("src") || "")
                    .split("?")[0]
                    .toLowerCase();
                if (src) return "src:" + src;

                const alt = String($image.attr("alt") || "").trim().toLowerCase();
                return alt ? "alt:" + alt : "";
            };

            // Legacy vertical sliders store their thumbnail slides in a
            // different order from the full-content slides. Normalize the
            // runtime DOM before Swiper assigns its slide indexes.
            const thumbnailsByIdentity = new Map();
            $thumbnailSlides.each(function (_, slide) {
                const key = getSlideIdentity($(slide), true);
                if (!key) return;
                if (!thumbnailsByIdentity.has(key)) thumbnailsByIdentity.set(key, []);
                thumbnailsByIdentity.get(key).push(slide);
            });

            const orderedThumbnailSlides = [];
            $mainSlides.each(function (_, slide) {
                const key = getSlideIdentity($(slide), false);
                const matches = thumbnailsByIdentity.get(key);
                if (matches?.length) orderedThumbnailSlides.push(matches.shift());
            });

            if (orderedThumbnailSlides.length === $mainSlides.length) {
                $thumbnailWrapper.append(orderedThumbnailSlides);
                $thumbnailSlides = $(thumbsId)
                    .children(".swiper-wrapper")
                    .children(".swiper-slide")
                    .not(".templatecontent,.template_slide");
            }

            const length = Math.min($mainSlides.length, $thumbnailSlides.length);
            const canLoopMain = length > 1;
            const minimumCenteredLoopSlides = desktopSlidesPerView + 2;
            const runtimeGroupCount = length > 1
                ? Math.max(1, Math.ceil(minimumCenteredLoopSlides / length))
                : 1;

            $thumbnailSlides.each(function (index, slide) {
                $(slide).attr("data-coker-thumb-index", index);
            });

            for (let group = 1; group < runtimeGroupCount; group++) {
                $thumbnailSlides.each(function (index, slide) {
                    const $clone = $(slide).clone(false, false);
                    $clone
                        .attr("data-coker-runtime-clone", "true")
                        .attr("data-coker-thumb-index", index);
                    $clone.find("[id]").addBack("[id]").removeAttr("id");
                    $thumbnailWrapper.append($clone);
                });
            }

            const runtimeThumbnailCount = $thumbnailWrapper
                .children(".swiper-slide")
                .not(".templatecontent,.template_slide")
                .length;
            const canLoopThumbs = length > 1 &&
                runtimeThumbnailCount >= minimumCenteredLoopSlides;
            var autoplay = obj.autoplay ? canLoopMain : false;

            // Runtime-only thumbnail copies allow Swiper 11 to use a real
            // centered loop with fewer than five source items. Main content
            // and persisted data are not duplicated.
            $thumbnailWrapper.children(".swiper-slide").removeClass("hidden-slide");
            $thumbnailWrapper
                .find("img, a")
                .attr("draggable", "false");
            $thumbnailWrapper
                .off("dragstart.cokerVerticalSwiper")
                .on("dragstart.cokerVerticalSwiper", "img, a", function (event) {
                    event.preventDefault();
                });
            var swiperThumbs = new Swiper(thumbsId, {
                slidesPerView: 1,
                direction: "horizontal",
                loop: canLoopThumbs,
                centeredSlides: canLoopThumbs,
                allowTouchMove: true,
                simulateTouch: true,
                grabCursor: true,
                threshold: 3,
                touchStartPreventDefault: true,
                touchMoveStopPropagation: true,
                preventClicks: true,
                preventClicksPropagation: true,
                watchSlidesProgress: true,
                slideToClickedSlide: true,
                breakpoints: {
                    768: {
                        direction: "vertical",
                        slidesPerView: desktopSlidesPerView,
                    },
                },
                effect: "coverflow",
                coverflowEffect: {
                    rotate: 0,
                    stretch: 0,
                    depth: 100,
                    modifier: 1,
                    slideShadows: true,
                },
            });

            // .swiper_thumbs contains the full slide content despite its
            // historical class name; it is the main carousel.
            const selfConfig = Object.assign({}, config, {
                loop: canLoopMain,
                slidesPerView: 1,
                direction: "horizontal",
                spaceBetween: 0,
                breakpoints: {
                    768: {
                        direction: "vertical",
                    },
                },
                navigation: {
                    nextEl: mainId + " .swiper_button_next",
                    prevEl: mainId + " .swiper_button_prev",
                },
            }, autoplay ? {
                autoplay: {
                    delay: 5000,
                    disableOnInteraction: false,
                }
            } : {});
            var swiper = new Swiper(mainId, selfConfig);
            let syncingThumbnailFromMain = false;
            let syncingMainFromThumbnail = false;

            const positionSelectedThumbnail = function (speed) {
                const realIndex = Number(swiper.realIndex) || 0;
                const isDesktop = window.matchMedia("(min-width: 768px)").matches;

                syncingThumbnailFromMain = true;
                if (isDesktop && canLoopThumbs) {
                    const targetIndex = realIndex + ((runtimeGroupCount - 1) * length);
                    swiperThumbs.slideToLoop(targetIndex, speed || 0, false);
                } else {
                    swiperThumbs.slideTo(realIndex, speed || 0, false);
                }

                const $thumbSlides = $(swiperThumbs.slides);
                $thumbSlides.removeClass("swiper-slide-thumb-active");
                $(swiperThumbs.slides[swiperThumbs.activeIndex])
                    .addClass("swiper-slide-thumb-active");
                syncingThumbnailFromMain = false;
            };

            const syncMainFromActiveThumbnail = function () {
                if (syncingThumbnailFromMain) return;

                const activeThumbnail = swiperThumbs.slides[swiperThumbs.activeIndex];
                const targetIndex = Number(
                    activeThumbnail?.getAttribute("data-coker-thumb-index")
                );
                if (!Number.isInteger(targetIndex) || targetIndex === swiper.realIndex) return;

                syncingMainFromThumbnail = true;
                swiper.slideToLoop(targetIndex);
                syncingMainFromThumbnail = false;
            };

            swiper.on('slideChangeTransitionStart', function () {
                if (syncingMainFromThumbnail) return;
                positionSelectedThumbnail(swiper.params.speed);
            });
            swiper.on('resize breakpoint', function () {
                positionSelectedThumbnail(0);
            });
            $(thumbsId + " .swiper_button_next")
                .off("click.cokerVerticalSwiper")
                .on("click.cokerVerticalSwiper", function () {
                    swiper.slideNext();
                });
            $(thumbsId + " .swiper_button_prev")
                .off("click.cokerVerticalSwiper")
                .on("click.cokerVerticalSwiper", function () {
                    swiper.slidePrev();
                });
            swiperThumbs.on('tap', function () {
                const clickedIndex = Number(
                    swiperThumbs.clickedSlide?.getAttribute("data-coker-thumb-index")
                );
                if (!Number.isInteger(clickedIndex) || clickedIndex === swiper.realIndex) return;

                syncingMainFromThumbnail = true;
                swiper.slideToLoop(clickedIndex);
                syncingMainFromThumbnail = false;
            });
            swiperThumbs.on('slideChange', syncMainFromActiveThumbnail);
            swiperThumbs.on('touchEnd', function () {
                window.requestAnimationFrame(syncMainFromActiveThumbnail);
            });
            swiperThumbs.on('slideChangeTransitionEnd', syncMainFromActiveThumbnail);
            swiperThumbs.on('transitionEnd', syncMainFromActiveThumbnail);
            positionSelectedThumbnail(0);

            $self.data("isInit", true)
            autoplay && $self.swiperBindEven(swiper);
        }
    });

    // 新增一個共用的 尚待調整
    $(".swiper_components").each(function () {
        var $self = $(this);
        const index = $self.index(this);
        if (!!!$self.data("isInit")) {
            $self.find(".swiper_thumbs_components > .swiper-wrapper").empty();
            if (typeof ($self.attr("id")) == "undefined") $self.attr("id", `id-${Math.random().toString(36).substring(2, 9)}-${Date.now()}`)
            var Id = "#" + $self.attr("id") + " .swiper";
            var totalSlide = $self.find('.swiper-slide').length;
            const canNext = totalSlide >= 2;
            var effect = $self.data("effect");
            var speed = $self.data("effect-speed");

            var swiperNumber = Number($self.data("swiperset-shownumber")) || 1;
            var autoplay = canNext && String($self.data("swiperset-autoplay")).toLowerCase() === "true";
            var autoplayDelay = Number($self.data("swiperset-autoplaydelay")) || 5000;

            var $thumbs = $self.find(".swiper_thumbs_components");
            var hasThumbs = $thumbs.length > 0;
            var swiperThumbs = null;

            if (hasThumbs) {
                var thumbsShowNumber_desktop = Number($thumbs.data("swiperset-thumbsshownum-desktop")) || 1;
                var thumbsShowNumber_tablet = Number($thumbs.data("swiperset-thumbsshownum-tablet")) || 1;
                var thumbsShowNumber_mobile = Number($thumbs.data("swiperset-thumbsshownum-mobile")) || 1;

                var thumbsSpaceBetween = Number($thumbs.data("swiperset-thumbs-spacebetween")) || 10;

                var thumbsRowNumber = Number($thumbs.data("swiperset-thumbs-rownumber")) || Math.ceil(totalSlide / thumbsShowNumber_desktop);

                swiperThumbs = new Swiper(`#${$self.attr("id")}  .swiper_thumbs_components`, {
                    breakpoints: {
                        0: {            // 手機
                            slidesPerView: thumbsShowNumber_mobile,
                            grid: {
                                rows: Math.min(3, Math.ceil(totalSlide / thumbsShowNumber_mobile)),
                                fill: 'row'
                            },
                            scrollbar: {
                                el: ".swiper-scrollbar",
                                hide: !(totalSlide > thumbsShowNumber_mobile),
                            }
                        },
                        768: {          // 平板
                            slidesPerView: thumbsShowNumber_tablet,
                            grid: {
                                rows: Math.min(3, Math.ceil(totalSlide / thumbsShowNumber_tablet)),
                                fill: 'row'
                            },
                            scrollbar: {
                                el: ".swiper-scrollbar",
                                hide: !(totalSlide > thumbsShowNumber_tablet),
                            }
                        },
                        1024: {         // 桌機
                            slidesPerView: thumbsShowNumber_desktop,
                            grid: {
                                rows: thumbsRowNumber,
                                fill: 'row'
                            },
                            scrollbar: {
                                el: `#${$self.attr("id")} .swiper-scrollbar`,
                                hide: !(totalSlide > thumbsShowNumber_desktop * thumbsRowNumber),
                            }
                        }
                    },
                    spaceBetween: thumbsSpaceBetween,
                    pagination: {
                        el: ".swiper-pagination",
                        clickable: true,
                    },
                });
            }
            
            if (typeof effect === 'undefined' || effect === false) effect = "slide";
            if (typeof speed === 'undefined' || speed === false) speed = 300;
            else speed = parseInt(speed);
            var selfConfig = Object.assign({}, config, {
                slidesPerView: swiperNumber,
                pagination: {
                    el: "#" + $self.attr("id") + " .swiper_pagination",
                    clickable: true,
                },
                navigation: {
                    nextEl: "#" + $self.attr("id") + " .swiper_button_next",
                    prevEl: "#" + $self.attr("id") + " .swiper_button_prev",
                },
                effect: effect,
                speed: speed
            }, hasThumbs ? {
                thumbs: {
                    swiper: swiperThumbs,
                }
            } : {}, autoplay ? {
                autoplay: {
                    delay: autoplayDelay,
                    disableOnInteraction: false,
                },
                loop: true
            } : {});

            if (!canNext) {
                $(`#${$self.attr("id")}`).find(".swiper_button_next,.swiper_button_prev").remove();
            }

            if (!$self.find(".swiper").hasClass("selfThumbs")) { //如果沒有swiper class的元素
                const $images = [];
                const $alts = [];
                const $class = [];
                $self.find(".swiper-slide img").each(function () { //遍歷所有thumnbs-image底下的img
                    $images.push(this.cokerLazyImageSource || $(this).attr("src")); //儲存到$images變數（LazyImage 管理的圖 src 可能是佔位圖，改取真實網址）
                    $alts.push($(this).attr("alt"));
                    if ($(this).closest('.swiper-slide').hasClass('backstageType')) {
                        $class.push('backstageType');
                    } else {
                        $class.push("");
                    }
                });
                if ($images.length > 1) {
                    for (let i = 0; i < $images.length; i++) { //生成Thumbs
                        const newSlide = `<div class="swiper-slide ${$class[i]}"><img src="${$images[i]}" alt="${$alts[i]}" /></div>`;
                        swiperThumbs.appendSlide(newSlide); //放入siwperThumbs
                    }
                }
            }
            swiperThumbs.slideTo(index, 0);
            var swiper = new Swiper(Id, selfConfig);
            $self.data("isInit", true)
            if (autoplay && swiper.slides.length - 2 > 1) {
                $self.swiperBindEven(swiper);
            }
            if (autoplay) PauseOnMouseEnter(swiper, $self.find(".swiper"))
        }
    });

    $(".swiper_same_height").each(function () {
        var $self = $(this);
        SameHeight($self);
    });

    $(window).resize(function () {
        $(".swiper_same_height").each(function () {
            var $self = $(this);
            SameHeight($self);
        });
    });
}

/*滑鼠覆蓋暫停輪播 pauseOnMouseEnter: true 無作用時使用*/
function PauseOnMouseEnter(swiper, $container) {
    $container.on("mouseenter", function () {
        swiper.autoplay.stop();
    })
    $container.on("mouseleave", function () {
        swiper.autoplay.start();
    })
}

/* 強制高度設置 */
function SameHeight($swiper) {
    var height = $swiper.find(".swiper-wrapper").css("height");
    $swiper.find(".swiper-wrapper .swiper-slide").each(function () {
        var $slide = $(this);
        $slide.css("min-height", height);
    });
}

/* 取得輪播 slide 內 iframe／video 的影片網址（切換 slide 時 iframe 的 src 會被清空並暫存到 data-src） */
function getSlideMediaSource(media) {
    const $media = $(media);
    return $media.attr("src") || $media.data("src") || $media.find("source").attr("src") || "";
}

/* 取得輪播 slide 內影片的封面圖：後台設定的封面 > video 的 poster > YouTube 預設縮圖 > 系統預設圖 */
function getSlideMediaPoster(media) {
    const $media = $(media);
    const poster = $media.closest(".swiper-slide").attr("data-coker-poster") || $media.attr("poster");
    if (poster) return poster;

    const youtubeId = getSlideMediaSource(media).match(/youtube(?:-nocookie)?\.com\/embed\/([\w-]{11})/);
    return youtubeId ? `https://img.youtube.com/vi/${youtubeId[1]}/hqdefault.jpg` : "/images/defaultImage/video.jpg";
}

const isVideoFile = function (url) {
    const videoExtensions = [".mp4", ".webm", ".ogg", ".mov"];
    return videoExtensions.some(ext => url.toLowerCase().endsWith(ext));
}
