// Please see documentation at https://docs.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// --[ GLOBAL VARIABLES ]----------------------------------------------------------------------------------

var _longDateFormat = "Do MMMM YYYY, hh:mm";

// --[ CSRF PROTECTION ]-----------------------------------------------------------------------------------

// Configure jQuery to automatically include the anti-forgery token in all AJAX requests
$(function() {
    var token = $('input[name="__RequestVerificationToken"]').val();
    if (token) {
        $.ajaxSetup({
            beforeSend: function(xhr) {
                xhr.setRequestHeader('X-CSRF-TOKEN', token);
            }
        });
    }
});

// inline event handlers are blocked by the content security policy, so forms ask for these with data attributes instead:
// data-confirm on a form asks before it's submitted, data-autosubmit on a select submits its form when it's changed
$(document).on('submit', 'form[data-confirm]', function (e) {
    if (!window.confirm($(this).data('confirm'))) {
        e.preventDefault();
    }
});

$(document).on('change', 'select[data-autosubmit]', function () {
    this.form.submit();
});

// -- [ FUNCTIONS ]----------------------------------------------------------------------------------------

function DoesBrowserSupportWebP() {
    //console.log("DoesBrowserSupportWebP()");
    var webpTested = false;
    var webpSupported = true;

    if (sessionStorage) {
        const sessionItem = sessionStorage.getItem("webpsupport");
        if (sessionItem != undefined) {
            //console.log(`DoesBrowserSupportWebP(): got webpsupport session item: ${sessionItem}`);
            webpTested = true;
            webpSupported = (sessionItem === "true");
        }
    }

    if (!webpTested) {
        // pre-version 11 macOS doesn't support webp.
        // caniuse.com states Safari version 14 required, but you can have new Safari on old macOS and this won't work.
        // some os' don't have a value for platform.os.version.
        // oct '21: Safari is reporting it's on an older macOS version that it really is, so falling back to browser version and old macOS be damned.
        if (typeof platform !== "undefined" && platform.os.version) 
        {
            const browserMainVersion = platform.version.substring(0, platform.version.indexOf("."));
            if (platform.os.family === "OS X" && browserMainVersion < 14 && platform.name === "Safari") {
                console.log("DoesBrowserSupportWebP(): No, because of old Safari on macOS");
                webpSupported = false;
            }
        }

        sessionStorage.setItem("webpsupport", webpSupported);
    }

    //console.log(`DoesBrowserSupportWebP(): webpSupported=${webpSupported}`);
    return webpSupported;
}

// aggressively encodes a piece of text to be placed into a URL.
// is not guaranteed to be reversible so best used just for aesthetic reasons.
// must match Helpers.EncodeParamForUrl() on the server exactly, as pages permanently redirect any other name to the one it produces.
function EncodeParamForUrl(parameter)
{
    // replace hyphens with underscores (all occurrences)
    parameter = parameter.replace(/-/g, "_");

    // replace spaces and slashes with hyphens
    parameter = parameter.replace(/ |\//g, "-");

    // remove some characters
    parameter = parameter.replace(/\(|\)|'|@|#/g, "");

    // then just lower case it
    return parameter.toLowerCase();
}

function NavigateToImage(galleryId, imageId, name) {
    window.location.href = `/i/${galleryId}/${imageId}/${EncodeParamForUrl(name)}`;
}

function GetCategoryUrl(categoryName) {
    const encodedCategoryName = EncodeParamForUrl(categoryName);
    return `/c/${encodedCategoryName}`;
}

function GetGalleryUrl(categoryName, galleryId, name) {
    const encodedName = EncodeParamForUrl(name);
    const encodedCategoryName = EncodeParamForUrl(categoryName);
    return `/g/${encodedCategoryName}/${galleryId}/${encodedName}`;
}

function GetImageUrl(galleryId, imageId, name) {
    const encodedName = EncodeParamForUrl(name);
    return `/i/${galleryId}/${imageId}/${encodedName}`;
}

// for high-dpi displays we need to request a larger image than the space we intend to view it in.
// this ensures images are as crisp as they can be for each client device.
function GetImageThumbnailUrl(files, element) {
    const cardInnerWidth = $(element).parent().parent().innerWidth();
    const cardInnerHeight = Math.round(cardInnerWidth / 1.52); // 1.52 is the ratio of height to width we'd like to show the image at
    return GetSizedImageUrl(files, cardInnerWidth, cardInnerHeight);
}

// returns the url of an image cropped to fill a box of the given size in css pixels, from the smallest pre-generated file that will look sharp.
function GetSizedImageUrl(files, width, height) {
    const scaledWidth = Math.round(width * window.devicePixelRatio);
    const scaledHeight = Math.round(height * window.devicePixelRatio);
    const doesBrowserSupportWebP = DoesBrowserSupportWebP();

    //console.log(`GetImageThumbnailUrl(): doesBrowserSupportWebP type: ${typeof (doesBrowserSupportWebP)}`);
    //console.log(`GetImageThumbnailUrl(): doesBrowserSupportWebP=${doesBrowserSupportWebP}`);

    // our pre-generated images use the WebP format. Some old browsers don't support
    // this, so for these, just return the original image as a fall-back.
    if (doesBrowserSupportWebP === false) {
        //console.log("GetImageThumbnailUrl(): returning first dio");
        return `/dio/${files.OriginalId}?w=${scaledWidth}&h=${scaledHeight}&mode=crop`;
    }

    // choose ImageFileSpec for scaled dimensions
    if (scaledWidth <= 800 && scaledHeight <= 800 && files.Spec800Id !== null) {
        //console.log("GetImageThumbnailUrl(): returning di800");
        return `/di800/${files.Spec800Id}?w=${scaledWidth}&h=${scaledHeight}&mode=crop`;
    } else if (scaledWidth <= 1920 && scaledHeight <= 1920 && files.Spec1920Id !== null) {
        //console.log("GetImageThumbnailUrl(): returning di800");
        return `/di1920/${files.Spec1920Id}?w=${scaledWidth}&h=${scaledHeight}&mode=crop`;
    } else if (scaledWidth <= 2560 && scaledHeight <= 2560 && files.Spec2560Id !== null) {
        //console.log("GetImageThumbnailUrl(): returning di800");
        return `/di2560/${files.Spec2560Id}?w=${scaledWidth}&h=${scaledHeight}&mode=crop`;
    } else if (scaledWidth <= 3840 && scaledHeight <= 3840 && files.Spec3840Id !== null) {
        //console.log("GetImageThumbnailUrl(): returning di800");
        return `/di3840/${files.Spec3840Id}?w=${scaledWidth}&h=${scaledHeight}&mode=crop`;
    } else {
        //console.log("GetImageThumbnailUrl(): returning second dio");
        return `/dio/${files.OriginalId}?w=${scaledWidth}&h=${scaledHeight}&mode=crop`;
    }
}

function IsTouchDevice()
{
    if ("ontouchstart" in window || window.TouchEvent)
        return true;

    if (window.DocumentTouch && document instanceof DocumentTouch)
        return true;

    const prefixes = ["", "-webkit-", "-moz-", "-o-", "-ms-"];
    const queries = prefixes.map(prefix => `(${prefix}touch-enabled)`);

    return window.matchMedia(queries.join(",")).matches;
}

function IsMobileDevice() {
    // needs to be touch-enabled and the resolution below a certain size, i.e. don't include touch-enabled laptops
    // as it's far more likely users will want to use touch-pad/keyboard/mouse to navigate images on those devices
    // of course the weakness with this determination is that mobile device screen sizes are likely to get bigger 
    // over time, so this will need to be updated now and then.

    const isScreenMobileDeviceSize = window.screen.width <= 1366 && window.screen.height <= 1366;
    return IsTouchDevice() && isScreenMobileDeviceSize;
}

function GetBackgroundImage(image) {
    if (image?.Files?.SpecLowResId) {
        return `url(/dilr/${image.Files.SpecLowResId})`;
    }
    return null;
}

function AddTagToCsv(tags, tag) {
    if (tags === undefined || tags === null || tags.length === 0)
        return tag;

    const array = tags.split(",");
    array.push(tag);
    return array.join(",");
}

function RemoveTagFromCsv(tags, tag) {
    if (tags === undefined || tags === null || tags.length === 0)
        return null;

    const array = tags.split(",");
    const newTags = array.filter(function(value, index, arr) {
        return value !== tag;
    });
    return newTags.join(",");
}

// determines if a tag csv contains a specific tag.
// better than a string contains() check as it looks for exact matches, not partial.
function TagsCsvContains(tags, tag) {
    if (tags === undefined || tags === null || tags.length === 0)
        return false;

    const array = tags.split(",");
    return array.includes(tag);
}

// converts a date to ticks, making it easier to transfer dates (as just numbers) to the API, avoiding any querystring encoding issues with normal datetime characters.
function DateToTicks(date) {
    const dateObj = new Date(date);
    return ((dateObj.getTime() * 10000) + 621355968000000000);
}

// when following a link to a comment, i.e. from a notification email or the admin comments list, scroll it into view
// and briefly highlight it so it's obvious which comment the link was for. comment anchors look like #c637450000000000000.
function FocusLinkedComment() {
    if (!/^#c\d+$/.test(window.location.hash))
        return;

    const comment = document.getElementById(window.location.hash.substring(1));
    if (!comment)
        return;

    // the browser jumps to the comment before scripts have finished laying out the page (i.e. sizing the photo), so jump again now it's settled.
    // centring it also keeps it clear of the fixed navigation bar.
    comment.scrollIntoView({ block: "center" });

    // the highlight stays once it's faded, so take it off any comment followed before this one,
    // and restart the animation if the same comment is followed again
    document.querySelectorAll(".comment-focus").forEach(focused => focused.classList.remove("comment-focus"));
    void comment.offsetWidth;
    comment.classList.add("comment-focus");
}

window.addEventListener("load", FocusLinkedComment);
window.addEventListener("hashchange", FocusLinkedComment);

// --[ THEME ]---------------------------------------------------------------------------------------------

// the layout's head script sets the theme before the page draws: the visitor's choice if they've made one with the
// toggle, otherwise their device's setting. this keeps the toggle in step and follows device changes until they choose.

const _themeStorageKey = "theme";
const _darkSchemeQuery = window.matchMedia ? window.matchMedia("(prefers-color-scheme: dark)") : null;

function GetStoredTheme() {
    try {
        const theme = localStorage.getItem(_themeStorageKey);
        return theme === "light" || theme === "dark" ? theme : null;
    } catch (e) {
        // storage can be blocked, e.g. by privacy settings, in which case the device setting applies
        return null;
    }
}

function GetCurrentTheme() {
    return document.documentElement.getAttribute("data-theme") === "dark" ? "dark" : "light";
}

function ApplyTheme(theme) {
    document.documentElement.setAttribute("data-theme", theme);
    UpdateThemeToggle();
}

function UpdateThemeToggle() {
    const toggle = document.getElementById("theme-toggle");
    if (toggle === null)
        return;

    const isDark = GetCurrentTheme() === "dark";
    const label = isDark ? "Switch to light mode" : "Switch to dark mode";
    toggle.setAttribute("aria-label", label);
    toggle.setAttribute("title", label);

    const icon = toggle.querySelector("i");
    icon.classList.toggle("bi-sun", isDark);
    icon.classList.toggle("bi-moon", !isDark);
}

$(function () {
    UpdateThemeToggle();

    $("#theme-toggle").on("click", function () {
        const theme = GetCurrentTheme() === "dark" ? "light" : "dark";
        try {
            localStorage.setItem(_themeStorageKey, theme);
        } catch (e) {
            // can't remember the choice, but still switch for this page
        }
        ApplyTheme(theme);
    });

    if (_darkSchemeQuery !== null) {
        _darkSchemeQuery.addEventListener("change", function (e) {
            if (GetStoredTheme() === null)
                ApplyTheme(e.matches ? "dark" : "light");
        });
    }
});
