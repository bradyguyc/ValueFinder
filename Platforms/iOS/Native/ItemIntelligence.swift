import Foundation
import FoundationModels

/// On-device identification. C# calls `vf_identify_json` and frees the result with `vf_free`.
/// The photo is attached on iOS 27. Text read from the image is included either way.
@_cdecl("vf_identify_json")
public func vf_identify_json(
    _ collection: UnsafePointer<CChar>?,
    _ hint: UnsafePointer<CChar>?,
    _ imagePath: UnsafePointer<CChar>?,
    _ ocr: UnsafePointer<CChar>?
) -> UnsafeMutablePointer<CChar>? {
    let collectionName = collection.map { String(cString: $0) } ?? ""
    let kind = hint.map { String(cString: $0) } ?? "collectible"
    let path = imagePath.map { String(cString: $0) } ?? ""
    let ocrText = ocr.map { String(cString: $0) } ?? ""
    let box = ResultBox()
    let semaphore = DispatchSemaphore(value: 0)
    Task.detached {
        box.json = await identify(collection: collectionName, hint: kind, imagePath: path, ocr: ocrText)
        semaphore.signal()
    }
    semaphore.wait()
    return strdup(box.json)
}

@_cdecl("vf_free")
public func vf_free(_ pointer: UnsafeMutablePointer<CChar>?) {
    free(pointer)
}

private final class ResultBox: @unchecked Sendable {
    var json = #"{"error":"Identification did not finish."}"#
}

private func identify(collection: String, hint: String, imagePath: String, ocr: String) async -> String {
    guard #available(iOS 27.0, *) else {
        return errorJson("Apple Intelligence photo identification needs iOS 27.")
    }
    return await identifyOnDevice(collection: collection, hint: hint, imagePath: imagePath, ocr: ocr)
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

    @Guide(description: "Edition, mark, mint mark, or variant. Use an empty string if unknown.")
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
private func identifyOnDevice(collection: String, hint: String, imagePath: String, ocr: String) async -> String {
    let model = SystemLanguageModel.default
    guard model.isAvailable else {
        return errorJson(unavailable(model.availability))
    }

    let instructions = """
    You identify one collectible in a photo so it can be priced.
    \(hintText(hint))
    The collection is named \(collection).
    Trust marks, tags, and dates that are visible. Do not invent a year or edition.
    The search query should find comparable listings.
    """
    let trimmedOcr = ocr.trimmingCharacters(in: .whitespacesAndNewlines)
    let ocrLine = trimmedOcr.isEmpty
        ? "No text was read from the photo."
        : "Text read from the photo:\n\(trimmedOcr)"

    let imageSession = LanguageModelSession(model: model, instructions: instructions)
    do {
        let response = try await imageSession.respond(
            to: Prompt {
                Attachment(imageURL: URL(fileURLWithPath: imagePath))
                "Name this item.\n\(ocrLine)"
            },
            generating: ItemIdentityPlan.self)
        return response.content.json()
    } catch {
        let textSession = LanguageModelSession(model: model, instructions: instructions)
        do {
            let response = try await textSession.respond(
                to: "Name this item from the text read off the photo.\n\(ocrLine)",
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
        return "This photo is a Department 56 Snowbabies figurine. Prefer the piece name printed on the base or hang tag."
    case "coin":
        return "This photo is a coin. Include country, denomination, year, and mint mark when they are visible."
    case "department56":
        return "This photo is a Department 56 village piece. Prefer the piece name and the village line, such as Dickens Village."
    default:
        return "This photo is a collectible. Name the object the way a seller would title a listing."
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
