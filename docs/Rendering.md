# Rendering and media ownership

With CSS OFF, TORB uses a single WinUI visual tree for navigation, page text, menus, settings and the local background. `RichTextBlock` owns native text layout, selection and `Hyperlink` hit testing. `ScrollViewer` scrolls that retained document. `MediaPlayerElement` presents local video in the same visual tree.

The former RichEdit/GDI compositor, glyph masks, screen readback and custom scroll repaint path have been removed. Background frames do not rebuild the document, read text pixels, stream RTF, reopen the media source or run an application frame timer. Image slides use two retained images and a native opacity animation. The hold timer schedules the next slide rather than repainting each frame.

## Readability and input

Reading focus applies translucent native text highlights only to text ranges. Background focus removes those underlays. The rest of the page remains transparent unless the user explicitly chooses a page background color. Menu opacity also controls the text underlay opacity.

`TextHighlighter.TextRange` counts text characters. `TextPointer.Offset` additionally counts structural element boundaries and must not be substituted for that index. Inline UI containers consume no text characters in a native highlight range. Highlights preserve each text or link color. Their rectangles are calculated by WinUI; they never define pointer hit areas.

Font changes, zoom and scrolling use the same layout that handles link activation. There is no font-width estimate, coordinate offset or invisible input window over the text.

## State and resource ownership

Navigation, Tor preparation and media playback have separate state owners. Navigation reaches a terminal state when the captured document is ready; optional images do not keep the main navigation indicator in LOADING. Media loading is reported separately and has a deadline. Stop cancels only the owned current operation.

Each asynchronous operation carries its ownership generation. Late navigation, decoder, connection or playback callbacks cannot overwrite a newer operation. Closing the app cancels owned work and waits for its media and Tor cleanup. It does not terminate other applications or another Tor instance.

A video player retains its source through pause/resume, mute, background focus and normal settings changes. Playback errors expose retry rather than silently leaving a dead player. Native players receive local filenames only. Site video is first downloaded through the selected TORB transport, bounded, validated as self-contained MP4 and placed in an owned temporary directory.

## Startup and distribution

The canonical executable is `src/TORB/TORB.csproj`; shared parsing, transport, persistence and lifecycle code lives in `src/TORB.Core`. `App.xaml` generates the WinUI metadata provider and merges the standard control resources. The custom STA entry point preserves the normal single-instance activation route.

The installer validates the actual published DLL for `IXamlMetadataProvider`, the version and the required app-local runtime/resource files. A build alone does not prove startup. Verification must also launch the real product and check the installed shortcut route after update.

## Verification boundaries

Automated lifecycle and transport checks, native screen observations, installer results and user observations are recorded separately. A static screenshot cannot establish continuous-frame flicker or smoothness. The normal installed app must be checked under the affected background and scrolling conditions before those defects are declared resolved.

## Primary references

- [WinUI RichTextBlock](https://learn.microsoft.com/windows/apps/develop/ui/controls/rich-text-block)
- [TextRange character indices](https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.documents.textrange)
- [Native highlight tests, including inline UI and hyperlinks](https://github.com/microsoft/microsoft-ui-xaml/blob/main/dxaml/test/native/external/foundation/graphics/rendering/TextHighlighterTests.cpp)
- [MediaPlayerElement](https://learn.microsoft.com/windows/apps/develop/media-playback/play-audio-and-video-with-mediaplayer)
- [Windows visual layer](https://learn.microsoft.com/windows/apps/develop/composition/visual-layer)
- [Programmatic WinUI application metadata requirement](https://github.com/microsoft/microsoft-ui-xaml/issues/7606)

## Standard CSS view

CSS ON uses a retained WebView2 control for actual grid/flex layout, responsive rules and standard hyperlink hit testing. The former typography-only CSS evaluator has been removed. CSS OFF retains the transparent native reading view described above. The CSS view requests a transparent WebView2 surface and uses a local transparent theme brush. Page transparency controls the root tint. Turning the preference off restores site backgrounds. Actual video composition depends on the WinUI visual bridge and needs a visible test. Chrome, menus and settings continue to use the configured local background.

The engine receives a sanitized in-memory document at a random synthetic HTTPS address. It never navigates directly to site URLs. Link clicks and engine Reload are routed back through BrowserRuntime, which performs the validated fetch using the currently selected direct/Tor transport. Toolbar Reload, F5 and Ctrl+R fetch the displayed URL without adding a history entry. Alt+Left and Alt+Right follow app history.

Engine page scripts, host objects, web messaging, password/autofill, permissions, downloads, frames, arbitrary form submissions and direct network requests are disabled. The original Yahoo search form submits one query to a private in-memory route. BrowserRuntime opens the validated Yahoo endpoint with the selected transport. Inline-only documents use bounded Jint execution. On Windows, pages with approved external scripts use a separate, muted, short-lived, private WebView2 instance to construct a snapshot. The visible WebView2 has page scripts disabled. CSP and request interception reject all resources other than the owned in-memory document and explicitly enabled, decoded page images. A private app-local loopback proxy only rejects requests and never forwards traffic; it is additional containment, without changing system proxy settings.

CSS ON permits HTTPS stylesheets from the page host. Only www.yahoo.co.jp also permits s.yimg.jp by default. Other hosts require a domain grant or the existing global CSS switch. An explicit denial takes precedence for an external host. Original stylesheet order and media queries survive JS processing. Redirects and bounded imports use the same policy and transport. Fonts and CSS image requests remain blocked.

The snapshot controller receives the captured markup and approved script bytes from memory. Resource interception rejects other URLs. CSP disallows connections, frames, workers and forms. The controller blocks downloads, permissions, popups, external URI schemes and further navigation. The app checks the resulting document again for HTTP references and filters media against the original markup. The visible page receives no executable scripts. The Yahoo managed loader declares a static, versioned dependency on its own host. The downloader resolves that dependency from the captured code and applies the same host and redirect checks before execution.

The external files pane lists captured resources before the corresponding feature is enabled. Allow and load enables the required features for this document. Saved grants apply again on pages with matching resources. The tab restores its prior switches on unrelated navigation. Video downloads still require a play action. The pane groups requests by exact IDN host. A temporary choice belongs to one captured page. Save writes only the host and its decision to external-domains.json. Saved changes invalidate cached CSS on subsequent renders. The transport checks each redirect for stylesheets, images and videos. External classic scripts from the captured markup require JS ON and explicit host permission, including on the same host. Each redirect requires permission. CSS defaults never grant script access. The downloader checks MIME type and integrity metadata before execution. JS cannot initiate network requests.

The private controller has an owned temporary profile. Closing clears browsing data, closes the view, waits for its browser process exit and removes that profile. Optional page images retain the existing original-document allowlist; JS-created media cannot acquire network access. Page video remains an explicit native-player action. CSS loading has its own bounded terminal status; a render failure exposes the native reading fallback.

Background tests use the production reader and CSS-view sources. An owned test window is never activated or shown. Computed layout, visibility, engine coordinate hit tests and default hyperlink actions are checked after scrolling and zoom changes. These checks do not replace a physical mouse test on the installed app. No screen input, recording controls or system volume are used.
