# Value Finder

Value Finder is a .NET MAUI app for pricing a collection from photos. Take several pictures in a row. Each one is saved and queued immediately, and the phone names the item with Apple Intelligence while you take the next photo. Current eBay asking prices are stored with the photo so you can review them later.

Snowbabies, Coins, and Department 56 are created the first time the app opens. Add any other collection from the Collections tab.

## Price sources

The number on an item is the median of current eBay asking prices from the Browse API. Sold eBay listings, Etsy, and LiveAuctioneers open in the browser for the same search.

Create a keyset at [developer.ebay.com](https://developer.ebay.com), then enter the App ID (Client ID) and Cert ID in Settings. Those values stay in secure storage on the device.

## On-device model

Naming a photo uses Apple Intelligence on iOS 27. The model sees the photo on the phone. A cloud model is not part of this path. If Apple Intelligence is off, or you are on the simulator, the app still saves the photo and uses any text it can read from the image.

## Build

On this Mac, from the repo root:

```bash
dotnet build ValueFinder.csproj -f net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64
```

The iOS build compiles `Platforms/iOS/Native/ItemIntelligence.swift` into the app. Apple Intelligence itself runs on a supported iPhone, not the simulator.
