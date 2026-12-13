import Foundation
import FoundationModels

/// On-device identification. C# calls `vf_identify_json` and frees the result with `vf_free`.
/// The photos are attached on iOS 27. Text read from them is included either way.
/// `boxImagePath` and `boxOcr` are empty when the item has no box photo. A box photo is attached first.
/// `extraPaths` is newline-separated paths of further pages. `extraOcr` uses the record separator between pages.
/// `guide` is the collection's identification instructions. Empty falls back to the built-in hint.
@_cdecl("vf_identify_json")
public func vf_identify_json(
    _ collection: UnsafePointer<CChar>?,
    _ hint: UnsafePointer<CChar>?,
    _ imagePath: UnsafePointer<CChar>?,
    _ ocr: UnsafePointer<CChar>?,
    _ boxImagePath: UnsafePointer<CChar>?,
    _ boxOcr: UnsafePointer<CChar>?,
    _ guide: UnsafePointer<CChar>?,
    _ extraPaths: UnsafePointer<CChar>?,
    _ extraOcr: UnsafePointer<CChar>?
) -> UnsafeMutablePointer<CChar>? {
    let itemPath = imagePath.map { String(cString: $0) } ?? ""
    let itemText = ocr.map { String(cString: $0) } ?? ""
    var pages = parsePages(
        paths: extraPaths.map { String(cString: $0) } ?? "",
        texts: extraOcr.map { String(cString: $0) } ?? "")
    if !itemPath.isEmpty {
        pages.insert(PageImage(path: itemPath, text: itemText), at: 0)
    }
    let photos = ItemPhotos(
        pages: pages,
        boxPath: boxImagePath.map { String(cString: $0) } ?? "",
        boxText: boxOcr.map { String(cString: $0) } ?? "")
    let collectionName = collection.map { String(cString: $0) } ?? ""
    let kind = hint.map { String(cString: $0) } ?? "collectible"
    let guideText = guide.map { String(cString: $0) } ?? ""
    let box = ResultBox()
    let semaphore = DispatchSemaphore(value: 0)
    Task.detached {
        box.json = await identify(collection: collectionName, hint: kind, guide: guideText, photos: photos)
        semaphore.signal()
    }
    semaphore.wait()
    return strdup(box.json)
}

/// Writes the coin collector note from facts C# already checked. Returns {"note":"..."} or {"error":"..."}.
@_cdecl("vf_coin_note_json")
public func vf_coin_note_json(_ facts: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    let text = facts.map { String(cString: $0) } ?? ""
    let box = ResultBox()
    let semaphore = DispatchSemaphore(value: 0)
    Task.detached {
        box.json = await coinNote(text)
        semaphore.signal()
    }
    semaphore.wait()
    return strdup(box.json)
}

private struct PageImage: Sendable {
    let path: String
    let text: String
}

private func parsePages(paths: String, texts: String) -> [PageImage] {
    let pathList = paths.split(separator: "\n", omittingEmptySubsequences: true).map { String($0) }
    let textList = texts.isEmpty ? [] : texts.components(separatedBy: "\u{1e}")
    return pathList.enumerated().map { index, path in
        PageImage(path: path, text: index < textList.count ? textList[index] : "")
    }
}

private struct ItemPhotos: Sendable {
    let pages: [PageImage]
    let boxPath: String
    let boxText: String

    var hasBox: Bool { !boxPath.isEmpty }

    var pageCount: Int { pages.count }

    var textLines: String {
        var blocks: [String] = []
        if hasBox {
            let box = boxText.trimmingCharacters(in: .whitespacesAndNewlines)
            blocks.append(box.isEmpty ? "No text was read from the box." : "Text read from the box (photo 1):\n\(box)")
        }
        if pages.count <= 1 && !hasBox {
            let item = pages.first?.text.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            blocks.append(item.isEmpty ? "No text was read from the photo." : "Text read from the photo:\n\(item)")
            return blocks.joined(separator: "\n\n")
        }
        for (index, page) in pages.enumerated() {
            let number = index + (hasBox ? 2 : 1)
            let item = page.text.trimmingCharacters(in: .whitespacesAndNewlines)
            blocks.append(item.isEmpty ? "No text was read from page \(number)." : "Text read from page \(number):\n\(item)")
        }
        return blocks.joined(separator: "\n\n")
    }

    /// Box first when there is one, then each page, capped so the on-device prompt stays within reach.
    var imageURLs: [URL] {
        var urls: [URL] = []
        if hasBox {
            urls.append(URL(fileURLWithPath: boxPath))
        }
        for page in pages where !page.path.isEmpty {
            urls.append(URL(fileURLWithPath: page.path))
        }
        return Array(urls.prefix(6))
    }
}

@_cdecl("vf_free")
public func vf_free(_ pointer: UnsafeMutablePointer<CChar>?) {
    free(pointer)
}

/// Recommends price sites for a collection. `catalog` is one "id: name - description" per line.
/// Returns {"primary":[ids],"alsoRead":[ids],"links":[ids],"reason":"..."} or {"error":"..."}.
@_cdecl("vf_recommend_sources_json")
public func vf_recommend_sources_json(
    _ collection: UnsafePointer<CChar>?,
    _ hint: UnsafePointer<CChar>?,
    _ catalog: UnsafePointer<CChar>?
) -> UnsafeMutablePointer<CChar>? {
    let collectionName = collection.map { String(cString: $0) } ?? ""
    let kind = hint.map { String(cString: $0) } ?? "collectible"
    let sites = catalog.map { String(cString: $0) } ?? ""
    let box = ResultBox()
    let semaphore = DispatchSemaphore(value: 0)
    Task.detached {
        box.json = await recommend(collection: collectionName, hint: kind, catalog: sites)
        semaphore.signal()
    }
    semaphore.wait()
    return strdup(box.json)
}

private func recommend(collection: String, hint: String, catalog: String) async -> String {
    guard #available(iOS 27.0, *) else {
        return errorJson("Apple Intelligence site picks need iOS 27.")
    }
    return await recommendOnDevice(collection: collection, hint: hint, catalog: catalog)
}

@available(iOS 27.0, *)
@Generable
private struct SourcePlan {
    @Guide(description: "One to three site ids whose prices best show what this kind of item is worth. Prefer sites with sold prices. Use only ids from the list.")
    var primary: [String]

    @Guide(description: "Other readable site ids worth checking for this kind of item. Use only ids from the list.")
    var alsoRead: [String]

    @Guide(description: "Sign-in site ids worth opening as links for this kind of item. Use only ids from the list.")
    var links: [String]

    @Guide(description: "One sentence on why these sites fit this collection.")
    var reason: String

    func json() -> String {
        let object: [String: Any] = ["primary": primary, "alsoRead": alsoRead, "links": links, "reason": reason]
        guard let data = try? JSONSerialization.data(withJSONObject: object),
              let text = String(data: data, encoding: .utf8) else {
            return errorJson("Apple Intelligence returned site picks that could not be saved.")
        }
        return text
    }
}

@available(iOS 27.0, *)
private func recommendOnDevice(collection: String, hint: String, catalog: String) async -> String {
    let model = SystemLanguageModel.default
    guard model.isAvailable else {
        return errorJson(unavailable(model.availability))
    }

    let instructions = """
    You choose which websites to check when pricing a collection of \(collection).
    \(hintText(hint))
    Sites marked readable can be read by the app. Sites marked sign-in can only be opened as links.
    Primary and alsoRead must be readable sites. Links must be sign-in sites.
    Choose sites where this kind of item is actually bought and sold.
    """
    let session = LanguageModelSession(model: model, instructions: instructions)
    do {
        let response = try await session.respond(
            to: "Sites:\n\(catalog)\n\nPick sites for the \(collection) collection.",
            generating: SourcePlan.self)
        return response.content.json()
    } catch {
        return errorJson(error.localizedDescription)
    }
}

private final class ResultBox: @unchecked Sendable {
    var json = #"{"error":"Identification did not finish."}"#
}

private func identify(collection: String, hint: String, guide: String, photos: ItemPhotos) async -> String {
    guard #available(iOS 27.0, *) else {
        return errorJson("Apple Intelligence photo identification needs iOS 27.")
    }
    return await identifyOnDevice(collection: collection, hint: hint, guide: guide, photos: photos)
}

@available(iOS 27.0, *)
@Generable
private struct ItemIdentityPlan {
    @Guide(description: "The piece's own printed name, such as A hug'll Make It Better or Colonial Church. Not the brand, the collection, or the word figurine. Use an empty string if no name is visible.")
    var title: String

    @Guide(description: "Maker, brand, or coin issuer. Use an empty string if unknown.")
    var maker: String

    @Guide(description: "Year or date printed on the object. Use an empty string if unknown.")
    var year: String

    @Guide(description: "Edition, mark, mint mark, variant, or the item number printed on the box. Use an empty string if unknown.")
    var edition: String

    @Guide(description: "Short marketplace search a collector would type. Include maker, name, and year when known. Do not include the words photo or image.")
    var searchQuery: String

    @Guide(description: "One sentence on what is visible and what is uncertain.")
    var notes: String

    func json() -> String {
        let object: [String: String] = [
            "title": title,
            "maker": maker,
            "year": year,
            "edition": edition,
            "searchQuery": searchQuery,
            "notes": notes
        ]
        guard let data = try? JSONSerialization.data(withJSONObject: object),
              let text = String(data: data, encoding: .utf8) else {
            return errorJson("Apple Intelligence returned a result that could not be saved.")
        }
        return text
    }
}

@available(iOS 27.0, *)
private func identifyOnDevice(collection: String, hint: String, guide: String, photos: ItemPhotos) async -> String {
    let model = SystemLanguageModel.default
    guard model.isAvailable else {
        return errorJson(unavailable(model.availability))
    }

    let collectionRules = guide.trimmingCharacters(in: .whitespacesAndNewlines)
    let boxRules = photos.hasBox ? """
    There are two photos of the same item. Photo 1 is the box it came in. Photo 2 is the item itself.
    Printed box text is the most reliable source for the exact name, series, item number, and year. Prefer it.
    Ignore store price stickers. Their numbers are store codes and prices, not the item number.
    The maker's item number is printed on the box itself, usually near the maker's name and often after # or with a dash, like 7945-6, with the year below it.
    Text read from gold or embossed print is often wrong, so read the item number and year from the box photo yourself.
    Use the item photo to confirm the box matches the item. If they do not match, say so in the notes and name the item.
    """ : ""
    let pageRules = photos.pageCount > 1 ? """
    There are \(photos.pageCount) photos of the same item, in order starting at photo 1.
    Each photo is another page. Read a catalog number and a series from a cover or a page header.
    A date in one slot is a coin in the album, not the name of the item.
    """ : ""
    let instructions = """
    You identify one collectible so it can be priced.
    \(collectionRules.isEmpty ? hintText(hint) : collectionRules)
    The collection is named \(collection).
    \(boxRules)
    \(pageRules)
    Trust marks, tags, and dates that are visible. Do not invent a year, mint mark, or edition.
    The search query should find comparable listings.
    """
    let ask = photos.hasBox
        ? "Name this item from its box and the item."
        : photos.pageCount > 1
            ? "Name this item from these \(photos.pageCount) photos."
            : "Name this item."
    let body = "\(ask)\n\(photos.textLines)"

    let urls = photos.imageURLs
    if !urls.isEmpty {
        let imageSession = LanguageModelSession(model: model, instructions: instructions)
        do {
            let response = try await imageSession.respond(
                to: identifyPrompt(urls: urls, body: body),
                generating: ItemIdentityPlan.self)
            return response.content.json()
        } catch {
            return await identifyFromText(model: model, instructions: instructions, photos: photos)
        }
    }
    return await identifyFromText(model: model, instructions: instructions, photos: photos)
}

@available(iOS 27.0, *)
private func identifyFromText(model: SystemLanguageModel, instructions: String, photos: ItemPhotos) async -> String {
    let textSession = LanguageModelSession(model: model, instructions: instructions)
    do {
        let response = try await textSession.respond(
            to: "Name this item from the text read off the photos.\n\(photos.textLines)",
            generating: ItemIdentityPlan.self)
        return response.content.json()
    } catch {
        return errorJson(error.localizedDescription)
    }
}

@available(iOS 27.0, *)
private func identifyPrompt(urls: [URL], body: String) -> Prompt {
    switch urls.count {
    case 1:
        return Prompt {
            Attachment(imageURL: urls[0])
            body
        }
    case 2:
        return Prompt {
            Attachment(imageURL: urls[0])
            Attachment(imageURL: urls[1])
            body
        }
    case 3:
        return Prompt {
            Attachment(imageURL: urls[0])
            Attachment(imageURL: urls[1])
            Attachment(imageURL: urls[2])
            body
        }
    case 4:
        return Prompt {
            Attachment(imageURL: urls[0])
            Attachment(imageURL: urls[1])
            Attachment(imageURL: urls[2])
            Attachment(imageURL: urls[3])
            body
        }
    case 5:
        return Prompt {
            Attachment(imageURL: urls[0])
            Attachment(imageURL: urls[1])
            Attachment(imageURL: urls[2])
            Attachment(imageURL: urls[3])
            Attachment(imageURL: urls[4])
            body
        }
    case 6...:
        return Prompt {
            Attachment(imageURL: urls[0])
            Attachment(imageURL: urls[1])
            Attachment(imageURL: urls[2])
            Attachment(imageURL: urls[3])
            Attachment(imageURL: urls[4])
            Attachment(imageURL: urls[5])
            body
        }
    default:
        return Prompt {
            body
        }
    }
}

@available(iOS 27.0, *)
@Generable
private struct CoinNotePlan {
    @Guide(description: "Two to four sentences. Use only the facts given. Do not state a price, grade, or melt value. Do not add a date that was not listed.")
    var note: String

    func json() -> String {
        let object: [String: String] = ["note": note]
        guard let data = try? JSONSerialization.data(withJSONObject: object),
              let text = String(data: data, encoding: .utf8) else {
            return errorJson("Apple Intelligence returned a note that could not be saved.")
        }
        return text
    }
}

private func coinNote(_ facts: String) async -> String {
    guard #available(iOS 27.0, *) else {
        return errorJson("Apple Intelligence notes need iOS 27.")
    }
    let model = SystemLanguageModel.default
    guard model.isAvailable else {
        return errorJson(unavailable(model.availability))
    }
    let instructions = """
    You write a short note about one coin or one coin album for a collector.
    Use only the facts in the message. Do not add dates, mint marks, prices, grades, or melt value.
    Follow the recommendation in the facts.
    """
    let session = LanguageModelSession(model: model, instructions: instructions)
    do {
        let response = try await session.respond(to: facts, generating: CoinNotePlan.self)
        return response.content.json()
    } catch {
        return errorJson(error.localizedDescription)
    }
}

private func hintText(_ hint: String) -> String {
    switch hint {
    case "snowbaby":
        return "The item is a Department 56 Snowbabies figurine. The title is the piece name printed on the box, such as A hug'll Make It Better, not Snowbabies figurine. Put the Department 56 item number, such as 7905-0, in the search query when it is visible."
    case "coin":
        return "The item may be a single coin or a Whitman folder album of coins. If a No. 9031 style catalog number is visible, name the folder and that number, not one date on a slot."
    case "department56":
        return "The item is a Department 56 village piece. The title is the piece name, such as Colonial Church, not Department 56. Put the village line and the item number in the search query when they are visible."
    default:
        return "The item is a collectible. Name the object the way a seller would title a listing."
    }
}

@available(iOS 27.0, *)
private func unavailable(_ availability: SystemLanguageModel.Availability) -> String {
    switch availability {
    case .available:
        return "Apple Intelligence is unavailable."
    case .unavailable(.deviceNotEligible):
        return "This iPhone cannot run Apple Intelligence."
    case .unavailable(.appleIntelligenceNotEnabled):
        return "Turn on Apple Intelligence in Settings."
    case .unavailable(.modelNotReady):
        return "Apple Intelligence is still downloading."
    case .unavailable(let other):
        return "Apple Intelligence is unavailable (\(other))."
    }
}

private func errorJson(_ message: String) -> String {
    guard let data = try? JSONSerialization.data(withJSONObject: ["error": message]),
          let text = String(data: data, encoding: .utf8) else {
        return "{\"error\":\"Apple Intelligence could not identify this item.\"}"
    }
    return text
}
