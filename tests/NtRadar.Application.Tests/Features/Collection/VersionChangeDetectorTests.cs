using NtRadar.Application.Features.Collection;

namespace NtRadar.Application.Tests.Features.Collection;

// Testes do detector de NT/versão nova (T-204): classificação por chave e comparação de hash
public class VersionChangeDetectorTests
{
    private const string HashA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string HashB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private static CollectedPublication Publication(string number = "2026.007", string? version = "1.10", string category = "NFE")
    {
        return new CollectedPublication(
            Number: number,
            Version: version,
            PublishedOn: new DateOnly(2026, 10, 1),
            PdfUrl: new Uri("https://example.com/nt.pdf"),
            CategoryCode: category,
            Title: "Nota Técnica " + number);
    }

    private static KnownNoteVersion Known(string number = "2026.007", string? version = "1.10", string category = "NFE", string? sha256 = HashA)
    {
        return new KnownNoteVersion(
            category,
            number,
            version,
            sha256,
            new Uri("https://example.com/nt.pdf"),
            new DateOnly(2026, 10, 1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7());
    }

    private static PublicationClassification ClassifySingle(CollectedPublication publication, params KnownNoteVersion[] known)
    {
        return Assert.Single(VersionChangeDetector.Classify([publication], known));
    }

    [Fact]
    public void Classify_UnknownNumber_IsNewNote()
    {
        PublicationClassification result = ClassifySingle(Publication(), Known(number: "2026.001"));

        Assert.Equal(PublicationKeyStatus.NewNote, result.Status);
        Assert.Null(result.Known);
    }

    [Fact]
    public void Classify_KnownNumberWithUnknownVersion_IsNewVersion()
    {
        PublicationClassification result = ClassifySingle(Publication(version: "1.20"), Known(version: "1.10"));

        Assert.Equal(PublicationKeyStatus.NewVersion, result.Status);
        Assert.Null(result.Known);
    }

    [Fact]
    public void Classify_KnownKey_IsKnownVersionWithSnapshot()
    {
        KnownNoteVersion known = Known();

        PublicationClassification result = ClassifySingle(Publication(), known);

        Assert.Equal(PublicationKeyStatus.KnownVersion, result.Status);
        Assert.Equal(known, result.Known);
    }

    [Fact]
    public void Resolve_KnownKeySameHash_IsUnchanged()
    {
        PublicationClassification classification = ClassifySingle(Publication(), Known(sha256: HashA));

        Assert.Equal(VersionChange.Unchanged, VersionChangeDetector.Resolve(classification, HashA));
    }

    [Fact]
    public void Resolve_KnownKeySameHashDifferentCase_IsUnchanged()
    {
        PublicationClassification classification = ClassifySingle(Publication(), Known(sha256: HashA));

        Assert.Equal(VersionChange.Unchanged, VersionChangeDetector.Resolve(classification, HashA.ToUpperInvariant()));
    }

    [Fact]
    public void Resolve_KnownKeyDifferentHash_IsRevised()
    {
        PublicationClassification classification = ClassifySingle(Publication(), Known(sha256: HashA));

        Assert.Equal(VersionChange.Revised, VersionChangeDetector.Resolve(classification, HashB));
    }

    [Fact]
    public void Resolve_KnownKeyWithoutStoredHash_IsHashRecorded()
    {
        PublicationClassification classification = ClassifySingle(Publication(), Known(sha256: null));

        Assert.Equal(VersionChange.HashRecorded, VersionChangeDetector.Resolve(classification, HashA));
    }

    [Fact]
    public void Resolve_NewNoteAndNewVersion_KeepTheirStatus()
    {
        PublicationClassification newNote = ClassifySingle(Publication(number: "2026.099"), Known());
        PublicationClassification newVersion = ClassifySingle(Publication(version: "2.00"), Known());

        Assert.Equal(VersionChange.NewNote, VersionChangeDetector.Resolve(newNote, HashA));
        Assert.Equal(VersionChange.NewVersion, VersionChangeDetector.Resolve(newVersion, HashA));
    }

    [Fact]
    public void Resolve_EmptyHash_Throws()
    {
        PublicationClassification classification = ClassifySingle(Publication(), Known());

        Assert.Throws<ArgumentException>(() => VersionChangeDetector.Resolve(classification, " "));
    }

    [Fact]
    public void Classify_DuplicateKeyInBatch_IsCollapsed()
    {
        CollectedPublication first = Publication();
        CollectedPublication duplicate = Publication(category: "nfe") with { Title = "Repetida" };

        IReadOnlyList<PublicationClassification> result = VersionChangeDetector.Classify([first, duplicate], []);

        PublicationClassification single = Assert.Single(result);
        Assert.Same(first, single.Publication);
        Assert.Equal(PublicationKeyStatus.NewNote, single.Status);
    }

    [Fact]
    public void Classify_DuplicateKeyInBatch_KeepsMostRecentPublishedOn()
    {
        // O portal pode listar a mesma versão duas vezes (ex.: republicada); vale a publicação mais recente,
        // na posição da primeira ocorrência (que decide quem cria a NT no lote)
        CollectedPublication older = Publication() with { PublishedOn = new DateOnly(2026, 9, 1) };
        CollectedPublication other = Publication(number: "2026.099");
        CollectedPublication newer = Publication(version: "1.10") with
        {
            PublishedOn = new DateOnly(2026, 10, 5),
            PdfUrl = new Uri("https://example.com/nt-corrigida.pdf"),
        };

        IReadOnlyList<PublicationClassification> result = VersionChangeDetector.Classify([older, other, newer], []);

        Assert.Equal(2, result.Count);
        Assert.Same(newer, result[0].Publication);
        Assert.Same(other, result[1].Publication);
    }

    [Fact]
    public void Classify_TwoVersionsOfNewNoteInBatch_SecondIsNewVersion()
    {
        IReadOnlyList<PublicationClassification> result = VersionChangeDetector.Classify(
            [Publication(version: "1.00"), Publication(version: "1.10")], []);

        Assert.Equal([PublicationKeyStatus.NewNote, PublicationKeyStatus.NewVersion], result.Select(r => r.Status));
    }

    [Fact]
    public void Classify_NullVersion_IsAValidVersionValue()
    {
        Assert.Equal(PublicationKeyStatus.KnownVersion, ClassifySingle(Publication(version: null), Known(version: null)).Status);
        Assert.Equal(PublicationKeyStatus.NewVersion, ClassifySingle(Publication(version: null), Known(version: "1.00")).Status);
        Assert.Equal(PublicationKeyStatus.NewVersion, ClassifySingle(Publication(version: "1.00"), Known(version: null)).Status);
    }

    [Fact]
    public void Classify_NullVersionDuplicatedInBatch_IsCollapsed()
    {
        IReadOnlyList<PublicationClassification> result = VersionChangeDetector.Classify(
            [Publication(version: null), Publication(version: null)], []);

        Assert.Single(result);
    }

    [Fact]
    public void Classify_VersionComparisonIgnoresCase()
    {
        // A versão é gravada em minúsculas no domínio (NoteVersion); a chave do detector segue a mesma regra
        PublicationClassification result = ClassifySingle(Publication(version: "1.10A"), Known(version: "1.10a"));

        Assert.Equal(PublicationKeyStatus.KnownVersion, result.Status);
    }

    [Fact]
    public void Classify_DifferentVersionTexts_AreDistinct()
    {
        PublicationClassification result = ClassifySingle(Publication(version: "1.03 - Corrigido"), Known(version: "1.03"));

        Assert.Equal(PublicationKeyStatus.NewVersion, result.Status);
    }

    [Fact]
    public void Classify_SameVersionWithDifferentCaseInBatch_IsCollapsed()
    {
        IReadOnlyList<PublicationClassification> result = VersionChangeDetector.Classify(
            [Publication(version: "1.10A"), Publication(version: "1.10a")], []);

        Assert.Single(result);
    }

    [Fact]
    public void Classify_JointNoteNumber_IsDistinctFromPlainNumber()
    {
        PublicationClassification result = ClassifySingle(Publication(number: "NTC 2025.001"), Known(number: "2025.001"));

        Assert.Equal(PublicationKeyStatus.NewNote, result.Status);
    }

    [Fact]
    public void Classify_CategoryAndNumber_AreCaseInsensitive()
    {
        PublicationClassification result = ClassifySingle(
            Publication(number: "ntc 2025.001", category: "nfe"),
            Known(number: "NTC 2025.001", category: "NFE"));

        Assert.Equal(PublicationKeyStatus.KnownVersion, result.Status);
    }

    [Fact]
    public void Classify_SameNumberInOtherCategory_IsNewNote()
    {
        PublicationClassification result = ClassifySingle(Publication(category: "CTE"), Known(category: "NFE"));

        Assert.Equal(PublicationKeyStatus.NewNote, result.Status);
    }

    [Fact]
    public void Classify_KeepsCollectedOrder()
    {
        IReadOnlyList<PublicationClassification> result = VersionChangeDetector.Classify(
            [Publication(number: "B"), Publication(number: "A"), Publication(number: "C")], []);

        Assert.Equal(["B", "A", "C"], result.Select(r => r.Publication.Number));
    }

    [Theory]
    [InlineData("1.0", "1.00")]
    [InlineData("v.1.0", "1.00")]
    [InlineData("1.02B", "1.02b")]
    [InlineData("V1-02b", "1.02b")]
    public void Classify_EquivalentVersionSpellings_AreTheSameKnownVersion(string collected, string stored)
    {
        PublicationClassification result = ClassifySingle(Publication(version: collected), Known(version: stored));

        Assert.Equal(PublicationKeyStatus.KnownVersion, result.Status);
    }

    [Fact]
    public void Classify_EquivalentVersionSpellingsInBatch_AreOne()
    {
        IReadOnlyList<PublicationClassification> result = VersionChangeDetector.Classify(
            [Publication(version: "1.0"), Publication(version: "v1.00")], []);

        Assert.Single(result);
    }
}
