using Ganss.Xss;
using LB.PhotoGalleries.Application;
using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Shared;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace LB.PhotoGalleries;

public class Helpers
{
    /// <summary>
    /// Retrieves the unique identifier for a currently logged-in user.
    /// The id is provided by the Identity Provider from the sub claim as part of the OpenID Connect authentication.
    /// </summary>
    public static string GetUserId(ClaimsPrincipal user)
    {
        return user.FindFirstValue("sub");
    }

    /// <summary>
    /// The claim we add to the sign-in cookie holding the URL of our hosted copy of the user's picture,
    /// so the header can show it without a database read on every page.
    /// </summary>
    public const string PictureClaimType = "urn:londonbikers:picture";

    /// <summary>
    /// The URL of the signed-in user's hosted picture, or null if they don't have one
    /// (or signed in before the claim was added, in which case it appears at their next sign-in).
    /// </summary>
    public static string GetUserPictureUrl(ClaimsPrincipal user)
    {
        var url = user?.FindFirstValue(PictureClaimType);
        return string.IsNullOrWhiteSpace(url) ? null : url;
    }

    /// <summary>
    /// The signed-in user's display name, from the name claim.
    /// </summary>
    public static string GetUserName(ClaimsPrincipal user)
    {
        return user?.FindFirstValue("name");
    }

    /// <summary>
    /// Returns a new unique identifier for an object.
    /// </summary>
    public static string CreateNewId()
    {
        return Guid.NewGuid().ToString().Replace("-", string.Empty);
    }

    /// <summary>
    /// The git commit this build of the site was made from, or null if it isn't known.
    /// The .NET SDK appends it to the informational version (e.g. 1.0.0+9e914bc7...) when building from a git checkout.
    /// </summary>
    public static string DeployedCommit { get; } = GetCommitHash(typeof(Helpers).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>
    /// Extracts the commit hash from an informational version such as 1.0.0+9e914bc76205dbb8f072bb1b69263fe796f45fdb.
    /// </summary>
    public static string GetCommitHash(string informationalVersion)
    {
        var plus = informationalVersion?.IndexOf('+') ?? -1;
        if (plus < 0)
            return null;

        var hash = informationalVersion[(plus + 1)..];
        return hash.Length >= 7 && hash.All(Uri.IsHexDigit) ? hash.ToLowerInvariant() : null;
    }

    /// <summary>
    /// How many avatar tints site.css defines (.avatar-tint-0 to .avatar-tint-5).
    /// </summary>
    public const int AvatarTintCount = 6;

    /// <summary>
    /// Picks the tint for someone's initials avatar from a key such as their user id, so the same person always gets the same colour.
    /// Uses FNV-1a rather than string.GetHashCode(), which .NET randomises each time the site starts.
    /// </summary>
    public static int GetAvatarTint(string key)
    {
        var hash = 2166136261;
        foreach (var c in key ?? string.Empty)
        {
            hash ^= c;
            hash *= 16777619;
        }

        return (int)(hash % AvatarTintCount);
    }

    /// <summary>
    /// The letter shown in someone's initials avatar.
    /// </summary>
    public static string GetInitial(string name)
    {
        return string.IsNullOrWhiteSpace(name) ? "?" : name.Trim()[..1].ToUpperInvariant();
    }

    /// <summary>
    /// Determines if a user is authorised to edit or delete a photos object.
    /// </summary>
    public static bool CanUserEditObject(ClaimsPrincipal user, string objectCreatedByUserId)
    {
        // users must be an administrator or have created the object to edit (and delete) a photos object
        if (user.IsInRole(Roles.Administrator.ToString()))
            return true;

        if (objectCreatedByUserId.HasValue() && GetUserId(user) == objectCreatedByUserId)
            return true;

        return false;
    }

    /// <summary>
    /// Determines if a user is authorised to edit or delete a photos object.
    /// </summary>
    public static bool CanUserEditObject(ClaimsPrincipal user, User objectCreatedByUser)
    {
        // users must be an administrator or have created the object to edit (and delete) a photos object
        if (user.IsInRole(Roles.Administrator.ToString()))
            return true;

        if (objectCreatedByUser != null)
            return CanUserEditObject(user, objectCreatedByUser.Id);

        return false;
    }

    /// <summary>
    /// Determines if a user can edit/delete a comment against an image or a gallery.
    /// </summary>
    /// <param name="comment">The comment to be edited/deleted.</param>
    /// <param name="gallery">The gallery the comment is made against, or the gallery the image resides in if the comment is against an image.</param>
    /// <param name="user">The user being tested for authorisation.</param>
    /// <returns>True if they can edit/delete the comment. Otherwise false.</returns>
    public static bool CanUserEditComment(Comment comment, Gallery gallery, ClaimsPrincipal user)
    {
        var userId = GetUserId(user);
        return user.IsInRole(Roles.Administrator.ToString()) || gallery.CreatedByUserId == userId || comment.CreatedByUserId == userId;
    }

    /// <summary>
    /// Encodes text we want to use as a URL parameter. Provides a simpler and more aesthetically pleasing encode than traditional Url Encode functions.
    /// </summary>
    public static string EncodeParamForUrl(string parameter)
    {
        return parameter
            .Replace("-", "_")
            .Replace(" ", "-")
            .Replace("/","-")
            .Replace("@", string.Empty)
            .Replace("'", string.Empty)
            .Replace("#", string.Empty)
            .Replace("(", string.Empty)
            .Replace(")", string.Empty)
            .ToLower();
    }

    /// <summary>
    /// Attempts to turn encoded parameters back into usable text. Will not undo lower-casing.
    /// </summary>
    public static string DecodeParameterFromUrl(string parameter)
    {
        return parameter.Replace("-", " ").Replace("_", "-");
    }

    /// <summary>
    /// Returns the name and model of the camera used to take a photo, if metadata allows.
    /// Attempts to de-duplicate manufacturer name from model name.
    /// </summary>
    public static string GetCameraName(Image image)
    {
        if (string.IsNullOrEmpty(image.Metadata.CameraMake) || string.IsNullOrEmpty(image.Metadata.CameraModel))
            return null;

        if (string.IsNullOrEmpty(image.Metadata.CameraModel) && !string.IsNullOrEmpty(image.Metadata.CameraMake))
            return image.Metadata.CameraMake;

        if (string.IsNullOrEmpty(image.Metadata.CameraMake) && !string.IsNullOrEmpty(image.Metadata.CameraModel))
            return image.Metadata.CameraModel;

        // got make and model info, try and de-dupe any mention of manufacturer from model
        // if the make is in the model, don't return the make
        if (image.Metadata.CameraModel.Contains(image.Metadata.CameraMake, StringComparison.CurrentCultureIgnoreCase))
            return image.Metadata.CameraModel;

        // sometimes the manufacturer is a long-form version of the one in the model so try and fish those out...
        var manufacturerWords = image.Metadata.CameraMake.Split(' ');
        if (manufacturerWords.Any(word => image.Metadata.CameraModel.Contains(word, StringComparison.CurrentCultureIgnoreCase)))
            return image.Metadata.CameraModel;

        // camera make doesn't seem to duplicate model so return both
        return image.Metadata.CameraMake + " " + image.Metadata.CameraModel;
    }

    public static string GetFirstParagraph(string text)
    {
        var paragraphs = GetParagraphs(text);
        return paragraphs != null ? paragraphs[0] : text;
    }

    public static string GetSubsequentParagraphs(string text)
    {
        var paragraphs = GetParagraphs(text);
        if (paragraphs == null)
            return null;

        if (paragraphs.Length == 1)
            return null;

        var subsequentParagraphs = string.Empty;
        for (var i = 1; i < paragraphs.Length; i++)
            subsequentParagraphs += paragraphs[i] + "\r\n\r\n";

        if (subsequentParagraphs.EndsWith("\r\n\r\n"))
            subsequentParagraphs = subsequentParagraphs.Substring(0, subsequentParagraphs.Length - 4);

        return subsequentParagraphs;

    }

    /// <summary>
    /// Turns a site-relative path, i.e. from Url.Action(), into an absolute URL on the configured base URL.
    /// </summary>
    public static string GetAbsoluteUrl(IConfiguration config, string path)
    {
        return config["BaseUrl"].TrimEnd('/') + "/" + path.TrimStart('/');
    }

    /// <summary>
    /// Works out if a name in a URL, i.e. a gallery or image name, is the canonical one for an object's actual name.
    /// Names are only in URLs for readability and aren't used to find objects, so any name would otherwise serve the same page.
    /// </summary>
    /// <param name="urlName">The name from the URL, as decoded by routing.</param>
    /// <param name="name">The object's actual name.</param>
    public static bool IsCanonicalUrlName(string urlName, string name)
    {
        return string.Equals(urlName, EncodeParamForUrl(name ?? string.Empty), StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns the absolute URL of an image.
    /// </summary>
    public static string GetFullImageUrl(IConfiguration config, Image image)
    {
        var baseUrl = config["BaseUrl"];
        if (!baseUrl.EndsWith("/"))
            baseUrl += "/";

        return $"{baseUrl}i/{image.GalleryId}/{image.Id}/{EncodeParamForUrl(image.Name)}";
    }

    /// <summary>
    /// Returns the absolute URL of an image that links to a specific user comment.
    /// </summary>
    public static string GetFullImageUrl(IConfiguration config, Image image, DateTime commentCreated)
    {
        var imageUrl = GetFullImageUrl(config, image);
        return $"{imageUrl}#c{commentCreated.Ticks}";
    }

    /// <summary>
    /// Returns the absolute URL of a gallery.
    /// </summary>
    public static string GetFullGalleryUrl(IConfiguration config, Gallery gallery)
    {
        var baseUrl = config["BaseUrl"];
        if (!baseUrl.EndsWith("/"))
            baseUrl += "/";

        var category = Server.Instance.Categories.GetCategory(gallery.CategoryId);
        var categoryParam = EncodeParamForUrl(category.Name);
        return $"{baseUrl}g/{categoryParam}/{gallery.Id}/{EncodeParamForUrl(gallery.Name)}";
    }

    /// <summary>
    /// Returns the absolute URL of a gallery that links to a specific user comment.
    /// </summary>
    public static string GetFullGalleryUrl(IConfiguration config, Gallery gallery, DateTime commentCreated)
    {
        var galleryUrl = GetFullGalleryUrl(config, gallery);
        return $"{galleryUrl}#c{commentCreated.Ticks}";
    }

    /// <summary>
    /// JSON settings for data written into a page's script blocks. Escapes &lt;, &gt;, &amp; and quotes as \u sequences, so a
    /// value containing &lt;/script&gt; can't end the script block and inject markup.
    /// </summary>
    public static readonly JsonSerializerSettings ScriptJsonSettings = new() { StringEscapeHandling = StringEscapeHandling.EscapeHtml };

    /// <summary>
    /// Serialises a value as JSON that's safe to write into a script block, i.e. var payload = @Helpers.ToScriptJson(model);
    /// </summary>
    public static IHtmlContent ToScriptJson(object value)
    {
        return new HtmlString(JsonConvert.SerializeObject(value, ScriptJsonSettings));
    }

    /// <summary>
    /// Sanitises HTML content to prevent XSS attacks whilst allowing safe HTML tags.
    /// Returns an HtmlString that can be rendered in Razor views.
    /// </summary>
    public static IHtmlContent SanitiseHtml(string html)
    {
        if (string.IsNullOrEmpty(html))
            return new HtmlString(string.Empty);

        var sanitiser = new HtmlSanitizer();

        // Configure allowed tags (basic formatting only)
        sanitiser.AllowedTags.Clear();
        sanitiser.AllowedTags.Add("p");
        sanitiser.AllowedTags.Add("br");
        sanitiser.AllowedTags.Add("strong");
        sanitiser.AllowedTags.Add("b");
        sanitiser.AllowedTags.Add("em");
        sanitiser.AllowedTags.Add("i");
        sanitiser.AllowedTags.Add("u");
        sanitiser.AllowedTags.Add("a");

        // Only allow safe attributes on links
        sanitiser.AllowedAttributes.Clear();
        sanitiser.AllowedAttributes.Add("href");
        sanitiser.AllowedAttributes.Add("title");

        // Ensure links open in new window and are safe
        sanitiser.AllowedSchemes.Clear();
        sanitiser.AllowedSchemes.Add("http");
        sanitiser.AllowedSchemes.Add("https");

        var sanitised = sanitiser.Sanitize(html);
        return new HtmlString(sanitised);
    }

    /// <summary>
    /// Validates that a file's magic number (file signature) matches an expected image format.
    /// This prevents malicious files being uploaded disguised as images by checking actual file content,
    /// not just the HTTP Content-Type header which can be spoofed.
    /// </summary>
    /// <param name="stream">The file stream to validate. Stream position will be reset to 0 after validation.</param>
    /// <returns>True if the file signature matches a valid image format (JPEG, PNG), false otherwise.</returns>
    public static bool ValidateImageFileSignature(Stream stream)
    {
        return Utilities.ValidateImageFileSignature(stream);
    }

    /// <summary>
    /// The page sizes admins can choose between on paged admin lists. The application tier caps page sizes at 100.
    /// </summary>
    public static readonly int[] AdminPageSizes = { 10, 25, 50, 100 };

    public const int DefaultAdminPageSize = 50;

    /// <summary>
    /// Returns the requested admin list page size if it's one of the allowed ones, otherwise the default.
    /// </summary>
    public static int GetAdminPageSize(int? requestedPageSize)
    {
        return requestedPageSize.HasValue && AdminPageSizes.Contains(requestedPageSize.Value) ? requestedPageSize.Value : DefaultAdminPageSize;
    }

    #region private methods
    /// <summary>
    /// Breaks text up into paragraphs.
    /// </summary>
    /// <summary>
    /// A paragraph break: a line break followed by one or more blank lines. A blank line can hold spaces, tabs or
    /// non-breaking spaces, as many descriptions imported from the old site do.
    /// </summary>
    private static readonly Regex ParagraphBreak = new(@"\r?\n(?:[ \t\u00a0]*\r?\n)+", RegexOptions.Compiled);

    /// <summary>
    /// Splits text into its paragraphs, or returns null if it doesn't have more than one.
    /// </summary>
    private static string[] GetParagraphs(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var paragraphs = ParagraphBreak.Split(text).Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
        return paragraphs.Length > 1 ? paragraphs : null;
    }
    #endregion
}

public enum Roles
{
    Administrator,
    Photographer
}

public static class HttpRequestExtensions
{
    public static Uri GetRawUrl(this HttpRequest request)
    {
        var httpContext = request.HttpContext;
        var requestFeature = httpContext.Features.Get<IHttpRequestFeature>();
        var url = $"{request.Scheme}://{request.Host}{requestFeature.RawTarget}";
        return new Uri(url);
    }
}

public static class HttpContextExtensions
{
    public const string CspNonceKey = "CspNonce";

    /// <summary>
    /// The Content-Security-Policy nonce for this request. Inline script blocks must carry it, i.e. &lt;script nonce="@Context.GetCspNonce()"&gt;.
    /// </summary>
    public static string GetCspNonce(this HttpContext context) => context.Items[CspNonceKey] as string;
}
