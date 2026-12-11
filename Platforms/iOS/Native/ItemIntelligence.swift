import Foundation
import FoundationModels

/// On-device identification. C# calls `vf_identify_json` and frees the result with `vf_free`.
/// The photos are attached on iOS 27. Text read from them is included either way.
/// `boxImagePath` and `boxOcr` are empty when the item has no box photo. A box photo is attached first.
@_cdecl("vf_identify_json")
public func vf_identify_json(
    _ collection: UnsafePointer<CChar>?,
    _ hint: UnsafePointer<CChar>?,
    _ imagePath: UnsafePointer<CChar>?,
    _ ocr: UnsafePointer<CChar>?,
    _ boxImagePath: UnsafePointer<CChar>?,
    _ boxOcr: UnsafePointer<CChar>?
) -> UnsafeMutablePointer<CChar>? {
    let photos = ItemPhotos(
        itemPath: imagePath.map { String(cString: $0) } ?? "",
        itemText: ocr.map { String(cString: $0) } ?? "",
        boxPath: boxImagePath.map { String(cString: $0) } ?? "",
        boxText: boxOcr.map { String(cString: $0) } ?? "")
    let collectionName = collection.map { String(cString: $0) } ?? ""
    let kind = hint.map { String(cString: $0) } ?? "collectible"
    let box = ResultBox()
    let semaphore = DispatchSemaphore(value: 0)
    Task.detached {
        box.json = await identify(collection: collectionName, hint: kind, photos: photos)
        semaphore.signal()
    }
    semaphore.wait()
    return strdup(box.json)
}

private struct ItemPhotos: Sendable {
    let itemPath: String
    let itemText: String
    let boxPath: String
    let boxText: String

    var hasBox: Bool { !boxPath.isEmpty }

    var textLines: String {
        let item = itemText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard hasBox else {
            return item.isEmpty ? "No text was read from the photo." : "Text read from the photo:\n\(item)"
        }
        let box = boxText.trimmingCharacters(in: .whitespacesAndNewlines)
        return [
            box.isEmpty ? "No text was read from the box." : "Text read from the box (photo 1):\n\(box)",
            item.isEmpty ? "No text was read from the item." : "Text read from the item (photo 2):\n\(item)"
        ].joined(separator: "\n\n")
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

private func identify(collection: String, hint: String, photos: ItemPhotos) async -> String {
    guard #available(iOS 27.0, *) else {
        return errorJson("Apple Intelligence photo identification needs iOS 27.")
    }
    return await identifyOnDevice(collection: collection, hint: hint, photos: photos)
}

@available(iOS 27.0, *)
@Generable
private struct ItemIdentityPlan {
    @Guide(description: "Specific name of the piece, coin, or object. Use an empty string if it cannot be named.")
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
private func identifyOnDevice(collection: String, hint: String, photos: ItemPhotos) async -> String {
    let model = SystemLanguageModel.default
    guard model.isAvailable else {
        return errorJson(unavailable(model.availability))
    }

    let boxRules = photos.hasBox ? """
    There are two photos of the same item. Photo 1 is the box it came in. Photo 2 is the item itself.
    Printed box text is the most reliable source for the exact name, series, item number, and year. Prefer it.
    Ignore store price stickers. Their numbers are store codes and prices, not the item number.
    The maker's item number is printed on the box itself, usually near the maker's name and often after # or with a dash, like 7905-0.
    Use the item photo to confirm the box matches the item. If they do not match, say so in the notes and name the item.
    """ : ""
    let instructions = """
    You identify one collectible so it can be priced.
    \(hintText(hint))
    The collection is named \(collection).
    \(boxRules)
    Trust marks, tags, and dates that are visible. Do not invent a year or edition.
    The search query should find comparable listings.
    """
    let ask = photos.hasBox ? "Name this item from its box and the item." : "Name this item."

    let imageSession = LanguageModelSession(model: model, instructions: instructions)
    do {
        let response = try await imageSession.respond(
            to: Prompt {
                if photos.hasBox {
                    Attachment(imageURL: URL(fileURLWithPath: photos.boxPath))
                }
                Attachment(imageURL: URL(fileURLWithPath: photos.itemPath))
                "\(ask)\n\(photos.textLines)"
            },
            generating: ItemIdentityPlan.self)
        return response.content.json()
    } catch {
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
}

private func hintText(_ hint: String) -> String {
    switch hint {
    case "snowbaby":
        return "The item is a Department 56 Snowbabies figurine. Prefer the piece name printed on the box, base, or hang tag. Collectors search by item number, so put the Department 56 item number, such as 7905-0, in the search query when it is visible."
    case "coin":
        return "The item is a coin. Include country, denomination, year, and mint mark when they are visible."
    case "department56":
        return "The item is a Department 56 village piece. Prefer the piece name and the village line, such as Dickens Village. Put the Department 56 item number in the search query when it is visible."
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
