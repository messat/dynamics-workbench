using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Azure.Core;
using Azure.Identity;
using Dynamics365Workbench.Models;
using Microsoft.Extensions.Options;

namespace Dynamics365Workbench.Services.PowerPlatform;

public sealed class PowerPlatformSolutionService : IPowerPlatformSolutionService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly PowerPlatformOptions _options;
    private readonly ILogger<PowerPlatformSolutionService> _logger;

    public PowerPlatformSolutionService(
        IHttpClientFactory httpClientFactory,
        IOptions<PowerPlatformOptions> options,
        ILogger<PowerPlatformSolutionService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public IReadOnlyList<string> GetMissingConfigurationKeys(string? environmentUrlOverride = null)
    {
        var missingKeys = new List<string>();
        var effectiveEnvironmentUrl = string.IsNullOrWhiteSpace(environmentUrlOverride)
            ? _options.EnvironmentUrl
            : environmentUrlOverride;

        if (string.IsNullOrWhiteSpace(effectiveEnvironmentUrl))
        {
            missingKeys.Add($"{PowerPlatformOptions.SectionName}:EnvironmentUrl");
        }

        if (string.IsNullOrWhiteSpace(_options.TenantId))
        {
            missingKeys.Add($"{PowerPlatformOptions.SectionName}:TenantId");
        }

        if (string.IsNullOrWhiteSpace(_options.ClientId))
        {
            missingKeys.Add($"{PowerPlatformOptions.SectionName}:ClientId");
        }

        if (string.IsNullOrWhiteSpace(_options.ClientSecret))
        {
            missingKeys.Add($"{PowerPlatformOptions.SectionName}:ClientSecret");
        }

        return missingKeys;
    }

    public async Task<string?> GetEnvironmentDisplayNameAsync(
        string? environmentUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        var missingKeys = GetMissingConfigurationKeys(environmentUrlOverride);
        if (missingKeys.Count > 0)
        {
            throw new InvalidOperationException(
                $"Set {string.Join(", ", missingKeys)} before reading Dataverse environment details.");
        }

        var environmentUri = NormalizeEnvironmentUrl(
            string.IsNullOrWhiteSpace(environmentUrlOverride)
                ? _options.EnvironmentUrl
                : environmentUrlOverride);

        var accessToken = await GetAccessTokenAsync(environmentUri, cancellationToken).ConfigureAwait(false);
        var requestUri = BuildCurrentOrganizationRequestUri(environmentUri);

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Add("OData-MaxVersion", "4.0");
        request.Headers.Add("OData-Version", "4.0");

        using var response = await _httpClientFactory
            .CreateClient()
            .SendAsync(request, cancellationToken)
            .ConfigureAwait(false);

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Dataverse current organization query failed with status {StatusCode} for {EnvironmentUrl}",
                response.StatusCode,
                environmentUri);

            throw BuildDataverseException(
                response.StatusCode,
                responseBody,
                environmentUri,
                "loading the environment display name");
        }

        var payload = JsonSerializer.Deserialize<RetrieveCurrentOrganizationResponse>(responseBody, SerializerOptions);
        return payload?.Detail?.FriendlyName;
    }

    public async Task<IReadOnlyList<PowerPlatformSolutionSummary>> GetSolutionsAsync(
        string? environmentUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        var missingKeys = GetMissingConfigurationKeys(environmentUrlOverride);
        if (missingKeys.Count > 0)
        {
            throw new InvalidOperationException(
                $"Set {string.Join(", ", missingKeys)} before loading Dataverse solutions.");
        }

        var environmentUri = NormalizeEnvironmentUrl(
            string.IsNullOrWhiteSpace(environmentUrlOverride)
                ? _options.EnvironmentUrl
                : environmentUrlOverride);

        var accessToken = await GetAccessTokenAsync(environmentUri, cancellationToken).ConfigureAwait(false);
        var requestUri = BuildSolutionsRequestUri(environmentUri);

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Add("OData-MaxVersion", "4.0");
        request.Headers.Add("OData-Version", "4.0");

        using var response = await _httpClientFactory
            .CreateClient()
            .SendAsync(request, cancellationToken)
            .ConfigureAwait(false);

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Dataverse solutions query failed with status {StatusCode} for {EnvironmentUrl}",
                response.StatusCode,
                environmentUri);

            throw BuildDataverseException(response.StatusCode, responseBody, environmentUri, "loading solutions");
        }

        var payload = JsonSerializer.Deserialize<SolutionListResponse>(responseBody, SerializerOptions) ??
                      new SolutionListResponse();

        return payload.Value
            .Select(solution => new PowerPlatformSolutionSummary
            {
                FriendlyName = solution.FriendlyName ?? string.Empty,
                UniqueName = solution.UniqueName ?? string.Empty,
                Version = solution.Version ?? string.Empty,
                IsManaged = solution.IsManaged,
                InstalledOn = solution.InstalledOn,
                ModifiedOn = solution.ModifiedOn,
                Description = solution.Description
            })
            .Where(solution => !solution.IsManaged)
            .OrderByDescending(solution => solution.ModifiedOn ?? solution.InstalledOn ?? DateTimeOffset.MinValue)
            .ThenBy(solution => solution.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<PowerPlatformSolutionExport> ExportUnmanagedSolutionAsync(
        string solutionUniqueName,
        string? solutionVersion = null,
        string? environmentUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(solutionUniqueName))
        {
            throw new InvalidOperationException("Choose a solution before exporting.");
        }

        var missingKeys = GetMissingConfigurationKeys(environmentUrlOverride);
        if (missingKeys.Count > 0)
        {
            throw new InvalidOperationException(
                $"Set {string.Join(", ", missingKeys)} before exporting Dataverse solutions.");
        }

        var environmentUri = NormalizeEnvironmentUrl(
            string.IsNullOrWhiteSpace(environmentUrlOverride)
                ? _options.EnvironmentUrl
                : environmentUrlOverride);

        var accessToken = await GetAccessTokenAsync(environmentUri, cancellationToken).ConfigureAwait(false);
        var requestUri = BuildExportRequestUri(environmentUri);

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Add("OData-MaxVersion", "4.0");
        request.Headers.Add("OData-Version", "4.0");
        request.Content = JsonContent.Create(new ExportSolutionRequest
        {
            SolutionName = solutionUniqueName,
            Managed = false
        });

        using var response = await _httpClientFactory
            .CreateClient()
            .SendAsync(request, cancellationToken)
            .ConfigureAwait(false);

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Dataverse solution export failed with status {StatusCode} for {SolutionName} in {EnvironmentUrl}",
                response.StatusCode,
                solutionUniqueName,
                environmentUri);

            throw BuildDataverseException(response.StatusCode, responseBody, environmentUri, "exporting the solution");
        }

        var payload = JsonSerializer.Deserialize<ExportSolutionResponse>(responseBody, SerializerOptions);
        if (string.IsNullOrWhiteSpace(payload?.ExportSolutionFile))
        {
            throw new InvalidOperationException(
                $"Dataverse did not return a solution file for '{solutionUniqueName}'.");
        }

        byte[] fileBytes;
        try
        {
            fileBytes = Convert.FromBase64String(payload.ExportSolutionFile);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException(
                $"Dataverse returned an invalid export payload for '{solutionUniqueName}'.",
                ex);
        }

        return new PowerPlatformSolutionExport
        {
            FileName = BuildDownloadFileName(solutionUniqueName, solutionVersion),
            Content = fileBytes
        };
    }

    public async Task<Guid> ImportSolutionAsync(
        byte[] solutionContent,
        string? environmentUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        if (solutionContent == null || solutionContent.Length == 0)
        {
            throw new InvalidOperationException("Solution content cannot be empty.");
        }

        var missingKeys = GetMissingConfigurationKeys(environmentUrlOverride);
        if (missingKeys.Count > 0)
        {
            throw new InvalidOperationException(
                $"Set {string.Join(", ", missingKeys)} before importing Dataverse solutions.");
        }

        var environmentUri = NormalizeEnvironmentUrl(
            string.IsNullOrWhiteSpace(environmentUrlOverride)
                ? _options.EnvironmentUrl
                : environmentUrlOverride);

        var accessToken = await GetAccessTokenAsync(environmentUri, cancellationToken).ConfigureAwait(false);
        var requestUri = BuildImportRequestUri(environmentUri);

        var importJobId = Guid.NewGuid();

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Add("OData-MaxVersion", "4.0");
        request.Headers.Add("OData-Version", "4.0");
        request.Content = JsonContent.Create(new ImportSolutionRequest
        {
            CustomizationFile = Convert.ToBase64String(solutionContent),
            OverwriteUnmanagedCustomizations = true,
            PublishWorkflows = true,
            ImportJobId = importJobId
        });

        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(10);

        using var response = await client
            .SendAsync(request, cancellationToken)
            .ConfigureAwait(false);

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Dataverse solution import failed with status {StatusCode} in {EnvironmentUrl}. Response: {ResponseBody}",
                response.StatusCode,
                environmentUri,
                responseBody);

            throw BuildDataverseException(response.StatusCode, responseBody, environmentUri, "importing the solution");
        }

        return importJobId;
    }

    private async Task<string> GetAccessTokenAsync(Uri environmentUri, CancellationToken cancellationToken)
    {
        var credential = new ClientSecretCredential(
            _options.TenantId,
            _options.ClientId,
            _options.ClientSecret);

        var token = await credential
            .GetTokenAsync(
                new TokenRequestContext(new[] { $"{environmentUri.GetLeftPart(UriPartial.Authority)}/.default" }),
                cancellationToken)
            .ConfigureAwait(false);

        return token.Token;
    }

    private Uri BuildSolutionsRequestUri(Uri environmentUri)
    {
        var apiVersion = NormalizeApiVersion(_options.ApiVersion);
        return new Uri(
            environmentUri,
            $"/api/data/{apiVersion}/solutions?$select=friendlyname,uniquename,version,ismanaged,installedon,modifiedon,description&$filter=ismanaged eq false&$orderby=modifiedon desc,friendlyname asc");
    }

    private Uri BuildExportRequestUri(Uri environmentUri)
    {
        var apiVersion = NormalizeApiVersion(_options.ApiVersion);
        return new Uri(environmentUri, $"/api/data/{apiVersion}/ExportSolution");
    }

    private Uri BuildImportRequestUri(Uri environmentUri)
    {
        var apiVersion = NormalizeApiVersion(_options.ApiVersion);
        return new Uri(environmentUri, $"/api/data/{apiVersion}/ImportSolution");
    }

    private Uri BuildCurrentOrganizationRequestUri(Uri environmentUri)
    {
        var apiVersion = NormalizeApiVersion(_options.ApiVersion);
        return new Uri(
            environmentUri,
            $"/api/data/{apiVersion}/RetrieveCurrentOrganization(AccessType=@p1)?@p1=Microsoft.Dynamics.CRM.EndpointAccessType'Default'");
    }

    private static string NormalizeApiVersion(string apiVersion)
    {
        var trimmed = string.IsNullOrWhiteSpace(apiVersion)
            ? "v9.2"
            : apiVersion.Trim().Trim('/');

        return trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : $"v{trimmed}";
    }

    private static Uri NormalizeEnvironmentUrl(string? environmentUrl)
    {
        if (string.IsNullOrWhiteSpace(environmentUrl))
        {
            throw new InvalidOperationException(
                "PowerPlatform:EnvironmentUrl must be set to a Dataverse environment URL such as https://yourorg.crm.dynamics.com.");
        }

        if (!Uri.TryCreate(environmentUrl, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "PowerPlatform:EnvironmentUrl must be a valid https URL such as https://yourorg.crm.dynamics.com.");
        }

        return new Uri(uri.GetLeftPart(UriPartial.Authority), UriKind.Absolute);
    }

    private static InvalidOperationException BuildDataverseException(
        HttpStatusCode statusCode,
        string responseBody,
        Uri environmentUri,
        string actionDescription)
    {
        var message = statusCode switch
        {
            HttpStatusCode.Unauthorized =>
                "Authentication failed. Check the tenant ID, client ID, and client secret for the Blacklight app registration.",
            HttpStatusCode.Forbidden =>
                "The app registration authenticated successfully, but it does not have Dataverse permission to read solutions in this environment.",
            HttpStatusCode.NotFound =>
                $"The Dataverse API was not found at {environmentUri}. Check that the environment URL points to the correct org.",
            _ =>
                $"Dataverse returned {(int)statusCode} ({statusCode}) while {actionDescription}."
        };

        var dataverseDetails = TryGetDataverseErrorMessage(responseBody);
        if (!string.IsNullOrWhiteSpace(dataverseDetails))
        {
            message = $"{message} {dataverseDetails}";
        }

        return new InvalidOperationException(message);
    }

    private static string BuildDownloadFileName(string solutionUniqueName, string? solutionVersion)
    {
        var versionSuffix = string.IsNullOrWhiteSpace(solutionVersion)
            ? "latest"
            : solutionVersion.Trim().Replace(".", "_");

        return $"{SanitizeFileName(solutionUniqueName)}_{SanitizeFileName(versionSuffix)}.zip";
    }

    private static string SanitizeFileName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "solution";
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        return string.Concat(value.Select(character => invalidChars.Contains(character) ? '_' : character));
    }

    private static string? TryGetDataverseErrorMessage(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return null;
        }

        try
        {
            var errorEnvelope = JsonSerializer.Deserialize<ErrorEnvelope>(responseBody, SerializerOptions);
            return errorEnvelope?.Error?.Message;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<ImportJobStatusResponse?> GetImportJobStatusAsync(
        Guid importJobId,
        string? environmentUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        var environmentUri = NormalizeEnvironmentUrl(
            string.IsNullOrWhiteSpace(environmentUrlOverride)
                ? _options.EnvironmentUrl
                : environmentUrlOverride);

        var accessToken = await GetAccessTokenAsync(environmentUri, cancellationToken).ConfigureAwait(false);

        var apiVersion = NormalizeApiVersion(_options.ApiVersion);
        var requestUri = new Uri(
            environmentUri,
            $"/api/data/{apiVersion}/importjobs?$filter=importjobid eq {importJobId:B}&$select=progress,solutionname");

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Add("OData-MaxVersion", "4.0");
        request.Headers.Add("OData-Version", "4.0");

        using var response = await _httpClientFactory
            .CreateClient()
            .SendAsync(request, cancellationToken)
            .ConfigureAwait(false);

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Failed to get import job status for {ImportJobId}: {StatusCode}",
                importJobId,
                response.StatusCode);
            return null;
        }

        _logger.LogInformation("Raw OData response for {ImportJobId}: {ResponseBody}", importJobId, responseBody);

        // OData $filter responses wrap results in a "value" array
        try
        {
            var collectionResponse = JsonSerializer.Deserialize<ODataCollectionResponse>(responseBody, SerializerOptions);
            if (collectionResponse?.Value == null || collectionResponse.Value.Count == 0)
            {
                _logger.LogWarning("Import job not found in Dataverse for {ImportJobId}", importJobId);
                return null;
            }

            return collectionResponse.Value[0];
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Failed to deserialize import job response for {ImportJobId}. Response: {ResponseBody}", importJobId, responseBody);
            throw;
        }
    }

    private sealed class ODataCollectionResponse
    {
        [JsonPropertyName("value")]
        public List<ImportJobStatusResponse> Value { get; set; } = new();
    }

    private sealed class SolutionListResponse
    {
        [JsonPropertyName("value")]
        public List<SolutionDto> Value { get; set; } = new();
    }

    private sealed class SolutionDto
    {
        [JsonPropertyName("friendlyname")]
        public string? FriendlyName { get; set; }

        [JsonPropertyName("uniquename")]
        public string? UniqueName { get; set; }

        [JsonPropertyName("version")]
        public string? Version { get; set; }

        [JsonPropertyName("ismanaged")]
        public bool IsManaged { get; set; }

        [JsonPropertyName("installedon")]
        public DateTimeOffset? InstalledOn { get; set; }

        [JsonPropertyName("modifiedon")]
        public DateTimeOffset? ModifiedOn { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }
    }

    private sealed class ExportSolutionRequest
    {
        [JsonPropertyName("SolutionName")]
        public string SolutionName { get; set; } = string.Empty;

        [JsonPropertyName("Managed")]
        public bool Managed { get; set; }
    }

    private sealed class ImportSolutionRequest
    {
        [JsonPropertyName("CustomizationFile")]
        public string CustomizationFile { get; set; } = string.Empty;

        [JsonPropertyName("OverwriteUnmanagedCustomizations")]
        public bool OverwriteUnmanagedCustomizations { get; set; }

        [JsonPropertyName("PublishWorkflows")]
        public bool PublishWorkflows { get; set; }

        [JsonPropertyName("ImportJobId")]
        public Guid ImportJobId { get; set; }
    }

    private sealed class ExportSolutionResponse
    {
        [JsonPropertyName("ExportSolutionFile")]
        public string? ExportSolutionFile { get; set; }
    }

    private sealed class RetrieveCurrentOrganizationResponse
    {
        [JsonPropertyName("Detail")]
        public CurrentOrganizationDetail? Detail { get; set; }
    }

    private sealed class CurrentOrganizationDetail
    {
        [JsonPropertyName("FriendlyName")]
        public string? FriendlyName { get; set; }
    }

    private sealed class ErrorEnvelope
    {
        [JsonPropertyName("error")]
        public ErrorDetails? Error { get; set; }
    }

    private sealed class ErrorDetails
    {
        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }

}
