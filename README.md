# Value Finder

Value Finder helps you catalog and price collectibles from photos. Take several pictures in a row—each item is saved, queued, and named automatically in the background while you keep shooting, and comparable marketplace prices are stored with the photo for you to review later.

- **Box + item capture:** If an item still has its box, turn on **Box + item** on the capture screen to photograph the box first and the item second, capturing the printed name, item number, and year from the label alongside the piece.
- **Multi-page coin albums:** Photograph up to 6 pages of a coin book as a single item, with collector notes highlighting visible dates and key dates.
- **Organized collections:** **Snowbabies**, **Coins**, and **Department 56** are created the first time the app opens, and you can add your own collections with custom item-code prefixes (like `SB-001`) and filter any collection as you type by name, item number, or code.

## Price sources

No API keys are needed. The app opens each marketplace's search page in a hidden web view and reads the prices off the page, the same way Safari would show them. eBay, Mercari sold, Etsy, Google Shopping, and Replacements are read this way. eBay sold, Heritage, LiveAuctioneers, and WorthPoint hide prices behind a sign-in, so they are only offered as links.

Each collection has its own site list under **Sites** on the collection page. Apple Intelligence recommends sites the first time a collection is used, and you can turn sites on or off and mark which ones are primary. An item shows the low-to-high range and the median of matching prices from its primary sites. If no primary site has a match, every enabled site is used and the note says so.

## On-device model

Naming a photo uses Apple Intelligence on iOS 27. The model sees the photo on the phone. A cloud model is not part of this path. If Apple Intelligence is off, or you are on the simulator, the app still saves the photo and uses any text it can read from the image.

## Architecture & Wiki

For a deeper look at how ValueFinder uses the on-device iOS model exposed by Apple Intelligence and pairs it with deterministic C# tools and configurable instructions, read **[Building ValueFinder: Using the On-Device iOS AI Model](https://github.com/bradyguyc/ValueFinder/wiki/Building-ValueFinder-Using-the-On-Device-iOS-Model)** on the [GitHub Wiki](https://github.com/bradyguyc/ValueFinder/wiki).

## Build

On this Mac, from the repo root:

```bash
dotnet build ValueFinder.csproj -f net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64
```

The iOS build compiles `Platforms/iOS/Native/ItemIntelligence.swift` into the app. Apple Intelligence itself runs on a supported iPhone, not the simulator.
