using System.Net;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Admin;

public sealed class CoverUploadTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private const int TwoMegabytes = 2 * 1024 * 1024;

    private AdminArrangement Admin => new(Api);

    public static TheoryData<string, byte[]> AcceptedImages => new()
    {
        { "image/png", AdminArrangement.Png() },
        { "image/jpeg", [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[60]] },
        { "image/webp", [.. "RIFF"u8, 0x24, 0, 0, 0, .. "WEBPVP8 "u8, .. new byte[48]] },
    };

    [Theory]
    [MemberData(nameof(AcceptedImages))]
    public async Task A_jpeg_png_or_webp_cover_is_served_back_as_uploaded(string contentType, byte[] bytes)
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());

        var upload = await AdminArrangement.UploadCoverAsync(admin, id, bytes, contentType, "capa");

        upload.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var coverId = (await AdminArrangement.GetAsync(admin, id)).CoverImageId;
        var image = await Api.CreateClient().GetAsync(
            new Uri($"/api/images/{coverId}", UriKind.Relative), TestContext.Current.CancellationToken);
        image.StatusCode.ShouldBe(HttpStatusCode.OK);
        image.Content.Headers.ContentType?.MediaType.ShouldBe(contentType);
        (await image.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(bytes);
    }

    [Fact]
    public async Task The_type_comes_from_the_bytes_not_from_what_the_browser_claims()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());

        await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png(), "image/jpeg", "capa.jpg");

        var coverId = (await AdminArrangement.GetAsync(admin, id)).CoverImageId;
        var image = await Api.CreateClient().GetAsync(
            new Uri($"/api/images/{coverId}", UriKind.Relative), TestContext.Current.CancellationToken);
        image.Content.Headers.ContentType?.MediaType.ShouldBe("image/png");
    }

    [Fact]
    public async Task A_cover_is_cached_for_long_and_revalidated_with_its_etag()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());
        await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png());
        var url = new Uri($"/api/images/{(await AdminArrangement.GetAsync(admin, id)).CoverImageId}", UriKind.Relative);
        var client = Api.CreateClient();

        var first = await client.GetAsync(url, TestContext.Current.CancellationToken);
        using var revalidation = new HttpRequestMessage(HttpMethod.Get, url);
        revalidation.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        var second = await client.SendAsync(revalidation, TestContext.Current.CancellationToken);

        first.Headers.CacheControl!.Public.ShouldBeTrue();
        first.Headers.CacheControl.MaxAge.ShouldBe(TimeSpan.FromDays(365));
        first.Headers.ETag.ShouldNotBeNull();
        second.StatusCode.ShouldBe(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task A_new_cover_replaces_the_old_one()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());
        await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png());
        var oldCover = (await AdminArrangement.GetAsync(admin, id)).CoverImageId;

        await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png(128));

        var newCover = (await AdminArrangement.GetAsync(admin, id)).CoverImageId;
        newCover.ShouldNotBe(oldCover);
        (await Api.CreateClient().GetAsync(
                new Uri($"/api/images/{oldCover}", UriKind.Relative), TestContext.Current.CancellationToken))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_cover_of_up_to_two_megabytes_is_accepted()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());

        var upload = await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png(TwoMegabytes));

        upload.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_cover_over_two_megabytes_is_refused()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());

        var upload = await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png(TwoMegabytes + 1));

        upload.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await AdminArrangement.GetAsync(admin, id)).CoverImageId.ShouldBeNull();
    }

    [Theory]
    [InlineData("image/gif", new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0, 0 })]
    [InlineData("image/png", new byte[] { 0x3C, 0x73, 0x76, 0x67, 0x3E, 0, 0, 0 })]
    [InlineData("image/png", new byte[0])]
    public async Task Anything_but_jpeg_png_or_webp_is_refused(string contentType, byte[] bytes)
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());

        var upload = await AdminArrangement.UploadCoverAsync(admin, id, bytes, contentType);

        upload.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await AdminArrangement.GetAsync(admin, id)).CoverImageId.ShouldBeNull();
    }

    [Fact]
    public async Task An_unknown_image_is_not_found()
    {
        var response = await Api.CreateClient().GetAsync(
            new Uri($"/api/images/{Guid.CreateVersion7()}", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_cover_for_an_unknown_event_is_not_found()
    {
        var admin = await Admin.SignInAsAdminAsync();

        var upload = await AdminArrangement.UploadCoverAsync(admin, Guid.CreateVersion7(), AdminArrangement.Png());

        upload.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
