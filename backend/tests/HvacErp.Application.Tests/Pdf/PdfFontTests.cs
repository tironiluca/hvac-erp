using HvacErp.Application.Common;
using HvacErp.Application.Pdf;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Services.Pdf;

namespace HvacErp.Application.Tests.Pdf;

public class PdfFontTests
{
    [Fact]
    public void Catalog_only_offers_bundled_families()
    {
        Assert.Equal(new[] { "Carlito", "Liberation Sans", "Liberation Serif", "Lato", "Liberation Mono" },
            PdfTemplateCatalog.FontFamilies);
        Assert.Equal("Carlito", new PdfPageConfig().FontFamily);
        foreach (var type in Enum.GetValues<PdfDocumentType>())
        {
            Assert.Equal("Carlito", PdfTemplateDefaults.Default(type).Page.FontFamily);
        }
    }

    [Theory]
    [InlineData("Calibri", "Carlito")]
    [InlineData("Arial", "Liberation Sans")]
    [InlineData("Times New Roman", "Liberation Serif")]
    [InlineData("Courier New", "Liberation Mono")]
    [InlineData("Verdana", "Liberation Sans")]
    [InlineData("Lato", "Lato")]
    [InlineData("  cALIBRI  ", "Carlito")]
    public async Task Legacy_templates_render_and_the_editor_receives_the_real_family(string legacy, string expected)
    {
        await using var db = TestDb.Create();
        var definition = PdfTemplateDefaults.Default(PdfDocumentType.Quote);
        definition.Page.FontFamily = legacy;
        var json = PdfJson.Serialize(definition);
        var row = new PdfTemplate
        {
            DocumentType = PdfDocumentType.Quote,
            Name = "Legacy template",
            IsActive = true,
            DefinitionJson = json,
        };
        db.PdfTemplates.Add(row);
        await db.SaveChangesAsync();

        var service = new PdfTemplateService(db, new FakeCurrentUser(role: UserRole.Admin),
            new QuestPdfQuoteDocumentGenerator(), new QuestPdfRepairDocumentGenerator(),
            new QuestPdfInstallationDocumentGenerator());

        var stored = await service.GetActiveDefinitionAsync(row.DocumentType);
        Assert.Equal(legacy, stored.Page.FontFamily);
        Assert.Equal(expected, PdfRenderSupport.ResolveFontFamily(stored.Page.FontFamily));
        PdfTemplateValidator.Validate(row.DocumentType, stored);
        Assert.Equal("%PDF"u8.ToArray(), service.RenderPreview(new(row.DocumentType, stored))[..4]);

        var editor = await service.GetAsync(row.Id);
        Assert.Equal(expected, editor.Definition.Page.FontFamily);
        Assert.Contains(expected, service.GetCatalog(row.DocumentType).FontFamilies);
        Assert.Equal(json, row.DefinitionJson);
        Assert.Equal(json, (await db.PdfTemplates.FindAsync(row.Id))!.DefinitionJson);

        // A normal edit/save is valid; the real family is persisted only on that explicit write.
        var updated = await service.UpdateAsync(row.Id, new(row.DocumentType, row.Name, editor.Definition));
        Assert.Equal(expected, updated.Definition.Page.FontFamily);
        Assert.Equal(expected, PdfJson.Deserialize(row.DefinitionJson).Page.FontFamily);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Not a bundled font")]
    public void Invalid_render_input_falls_back_but_validation_still_rejects_it(string? family)
    {
        Assert.Equal("Carlito", PdfRenderSupport.ResolveFontFamily(family));
        var definition = PdfTemplateDefaults.Default(PdfDocumentType.Quote);
        definition.Page.FontFamily = family!;
        Assert.Throws<BusinessRuleException>(() => PdfTemplateValidator.Validate(PdfDocumentType.Quote, definition));
    }

    public static IEnumerable<object[]> DocumentLanguageFonts =>
        from type in Enum.GetValues<PdfDocumentType>()
        from language in PdfLabels.Supported
        from family in PdfTemplateCatalog.FontFamilies
        select new object[] { type, language, family };

    [Theory]
    [MemberData(nameof(DocumentLanguageFonts))]
    public void Every_offered_font_renders_every_document_in_every_language(
        PdfDocumentType type, string language, string family)
    {
        var service = new PdfTemplateService(null!, new FakeCurrentUser(), new QuestPdfQuoteDocumentGenerator(),
            new QuestPdfRepairDocumentGenerator(), new QuestPdfInstallationDocumentGenerator());
        var definition = PdfTemplateDefaults.Default(type, language);
        definition.Page.FontFamily = family;

        var pdf = service.RenderPreview(new(type, definition));

        Assert.False(QuestPDF.Settings.UseSystemFonts);
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
    }

    [Fact]
    public void All_vendored_faces_and_licences_are_in_the_test_output()
    {
        var fontDirectory = Path.Combine(AppContext.BaseDirectory, "PdfFonts");
        foreach (var family in new[] { "Carlito", "LiberationSans", "LiberationSerif", "LiberationMono" })
        {
            foreach (var style in new[] { "Regular", "Bold", "Italic", "BoldItalic" })
            {
                Assert.True(File.Exists(Path.Combine(fontDirectory, $"{family}-{style}.ttf")),
                    $"{family}-{style}.ttf missing from test output");
            }
        }
        Assert.True(File.Exists(Path.Combine(fontDirectory, "Carlito-OFL.txt")));
        Assert.True(File.Exists(Path.Combine(fontDirectory, "Liberation-OFL.txt")));
    }
}
