using System.Text.Json;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.AspNetCore.Http;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    // Pure contracts and in-memory image bytes only; not SQL, model or browser proof.
    private static void AssistantProductContracts(BackofficeSandbox box)
    {
        var entity = box.Db.Model.FindEntityType(typeof(AssistantProductOperation));
        Require(entity != null && entity.FindProperty(nameof(AssistantProductOperation.Revision))!.IsConcurrencyToken &&
            entity.GetForeignKeys().Any(fk => fk.PrincipalEntityType.ClrType == typeof(EtheriT.Coker.Web.Core.Models.User)) &&
            entity.GetForeignKeys().Any(fk => fk.PrincipalEntityType.ClrType == typeof(Website)),
            "Product workflow mapping must register the actual user and website entity types with concurrency protection.");
        var data = new AssistantProductData { Title = "測試商品", Introduction = "測試簡介", Publish = false, NoStockManagement = false,
            Variants = [new() { Price = 120, Stock = 3 }] };
        Require(AssistantProductDraft.Missing(data, 0, false, 0).Length == 0, "A fully specified single product must be previewable.");
        data.Variants[0].Price = null;
        Require(AssistantProductDraft.Missing(data, 0, false, 0).Length > 0 && AssistantProductDraft.Missing(data, 0, true, 0).Length == 0,
            "Price requirements must follow site settings rather than invented defaults.");
        data.Variants[0].Price = 1.25m;
        Require(AssistantProductDraft.Missing(data, 0, false, 0).Length > 0 && AssistantProductDraft.Missing(data, 0, false, 2).Length == 0, "Currency precision must be checked.");
        data.Variants[0].Stock = null;
        Require(AssistantProductDraft.Missing(data, 0, false, 2).Length > 0, "Managed stock cannot be guessed.");
        data.NoStockManagement = true;
        data.ImageIndexes = [0]; data.CoverIndex = 1;
        Require(AssistantProductDraft.Missing(data, 1, false, 2).Length > 0, "Cover must refer to a selected owned image.");
        data.CoverIndex = 0; data.Uncertainties = ["標示不清楚"];
        Require(AssistantProductDraft.Missing(data, 1, false, 2).Contains("標示不清楚"), "Unresolved image facts must prevent approval.");
        data.Uncertainties = []; data.Title = "<script>alert(1)</script>";
        data.Sections = [new() { Heading = "<img onerror=alert(1)>", Body = "安全文字", ImageIndex = 0 }];
        var canvas = AssistantProductDraft.Canvas(data, _ => "/image?a=1&b=2", "fixture");
        Require(!canvas.Contains("<script>") && !canvas.Contains("<img onerror=") && canvas.Contains("&lt;script&gt;") && canvas.Contains("&amp;b=2"),
            "Generated editable canvas must encode model text and URLs, never accept model HTML.");
        var valid = JsonSerializer.Serialize(new { data, questions = Array.Empty<string>() }, AssistantProductDraft.Json);
        Require(AssistantProductDraft.Parse(valid).Data.Title == data.Title, "Strict structured draft must round-trip.");
        foreach (var invalid in new[] { "{}", "[]", valid.Replace("\"title\":", "\"title\":\"duplicate\",\"title\":"), valid.Replace("\"stock\":null", "\"stock\":-1") })
        {
            var rejected = false;
            try { AssistantProductDraft.Parse(invalid); } catch (AiInputException) { rejected = true; }
            Require(rejected, "Malformed, duplicate or negative model data must be rejected before persistence.");
        }
        Require(AssistantProductWorkflow.Control("{\"intent\":\"confirm\"}") == "confirm", "Confirmation intent must use the strict contract.");
        foreach (var invalid in new[] { "OK", "[]", "{\"intent\":\"confirm\",\"extra\":true}", "{\"intent\":\"execute\"}" })
        {
            var rejected = false;
            try { AssistantProductWorkflow.Control(invalid); } catch (AiInputException) { rejected = true; }
            Require(rejected, "Invalid classifier output cannot authorize a write.");
        }
        var operation = new AssistantProductOperation { PreviewText = "confirmed preview", State = "ready" };
        Require(AssistantProductWorkflow.SamePreview(operation, [new("assistant", "confirmed preview"), new("user", "OK")]) &&
            !AssistantProductWorkflow.SamePreview(operation, [new("assistant", "other context"), new("user", "OK")]), "A bare confirmation must be bound to the actual last server preview.");
        using var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.White, 20, 10);
        image.Format = ImageMagick.MagickFormat.Png;
        using var stream = new MemoryStream(image.ToByteArray());
        var original = new FormFile(stream, 0, stream.Length, "files", "test.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
        using var variants = ProductImageVariants.Create(original);
        Require(variants.Files.Count == 3 && ReferenceEquals(variants.Files[0], original), "Single original must retain standard original/display/thumbnail ordering.");
        using var display = new ImageMagick.MagickImage(variants.Files[1].OpenReadStream());
        using var thumbnail = new ImageMagick.MagickImage(variants.Files[2].OpenReadStream());
        Require(display.Width == 500 && thumbnail.Width == 300 && ProductImageVariants.DisplayPolicy(700).Width == 800 && ProductImageVariants.DisplayPolicy(1500).Width == 1000,
            "Server variants must match standard product image width policies without client-side OCR or resizing.");
    }
}
