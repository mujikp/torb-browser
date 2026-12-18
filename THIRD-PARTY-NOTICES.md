# Third-party notices

TORB is licensed under MIT. Third-party components retain their own licenses.

- AngleSharp 1.11.0 — MIT, Copyright AngleSharp contributors. https://github.com/AngleSharp/AngleSharp
- AngleSharp.Css 1.5.0 — MIT, Copyright AngleSharp contributors. https://github.com/AngleSharp/AngleSharp.Css
- AngleSharp.Js 1.3.0 — MIT, Copyright AngleSharp contributors. https://github.com/AngleSharp/AngleSharp.Js
- Jint 4.18.2 — BSD-2-Clause, Copyright Jint contributors. https://github.com/sebastienros/jint
- Acornima 1.9.1 — BSD-3-Clause, Copyright Adam Simon and upstream contributors. https://github.com/adams85/acornima
- .NET / Windows Desktop runtime — Microsoft and .NET contributors, MIT and third-party notices included with the self-contained runtime. https://github.com/dotnet/runtime
- Bundled Tor expert bundle: see Runtime/docs/tor.txt, openssl.txt, libevent.txt, zlib.txt, lyrebird.txt and conjure.txt. The original bundle metadata is in docs/tor-bundle.json. These files and their notices must be retained when distributing Runtime.

Background video uses Windows media APIs. No FFmpeg or VLC binary is distributed or required by the application. Video codecs depend on the user's Windows installation.

Full license texts for AngleSharp and the included .NET runtime are in ThirdParty/.

The rebuilt Windows shell uses the modular Microsoft.WindowsAppSDK.WinUI 2.7.2 package with Base, Foundation and InteractiveExperiences dependencies. Microsoft Windows App SDK license terms and upstream notices are included in ThirdParty/WindowsAppSDK-*.txt. The SDK is deployed app-locally; TORB does not install a shared Windows App SDK runtime or a service. https://github.com/microsoft/WindowsAppSDK

WinUI's WebView2 SDK dependency retains its included license and notice in ThirdParty/WebView2-*.txt. TORB's reading surface uses RichTextBlock and does not instantiate WebView2 or install the WebView2 Runtime. https://github.com/MicrosoftEdge/WebView2Feedback
