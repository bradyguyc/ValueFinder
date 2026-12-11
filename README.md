# Value Finder

Value Finder is a .NET MAUI app for pricing a collection from photos. Take several pictures in a row. Each one is saved and queued immediately, and the phone names the item with Apple Intelligence while you take the next photo. Prices from several marketplaces are stored with the photo so you can review them later.

If the item still has its box, turn on **Box + item** on the capture screen. The app asks for the box first and then the item, and sends both photos to Apple Intelligence together. The box label usually gives the exact name, item number, and year.

Snowbabies, Coins, and Department 56 are created the first time the app opens. Add any other collection from the Collections tab.

## Price sources

No API keys are needed. The app opens each marketplace's search page in a hidden web view and reads the prices off the page, the same way Safari would show them. eBay, Mercari sold, Etsy, Google Shopping, and Replacements are read this way. eBay sold, Heritage, LiveAuctioneers, and WorthPoint hide prices behind a sign-in, so they are only offered as links.

Each collection has its own site list under **Sites** on the collection page. Apple Intelligence recommends sites the first time a collection is used, and you can turn sites on or off and mark which ones are primary. An item shows the low-to-high range and the median of matching prices from its primary sites. If no primary site has a match, every enabled site is used and the note says so.

## On-device model

Naming a photo uses Apple Intelligence on iOS 27. The model sees the photo on the phone. A cloud model is not part of this path. If Apple Intelligence is off, or you are on the simulator, the app still saves the photo and uses any text it can read from the image.

## Build

On this Mac, from the repo root:

```bash
dotnet build ValueFinder.csproj -f net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64
```

The iOS build compiles `Platforms/iOS/Native/ItemIntelligence.swift` into the app. Apple Intelligence itself runs on a supported iPhone, not the simulator.
