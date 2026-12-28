// The web build (M12w): the page's query for its asset URLs (window.hasuAssetQuery), which HasuPaths.Url appends to every
// StreamingAssets URL: a page that loads the walk from the site's CDN puts its prefix signature there (hasu-web-reader's
// docs/asset-server.md, "Prefix signatures"). Empty when the page sets none (a local server).
mergeInto(LibraryManager.library, {
  HasuAssetQuery: function () {
    var q = (typeof window !== "undefined" && window.hasuAssetQuery) || "";
    var size = lengthBytesUTF8(q) + 1;
    var buf = _malloc(size);
    stringToUTF8(q, buf, size);
    return buf;
  },
});
