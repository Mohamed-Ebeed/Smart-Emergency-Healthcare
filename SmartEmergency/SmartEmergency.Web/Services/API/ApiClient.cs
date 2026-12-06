
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace SmartEmergency.Web.Services.Api
{
    public class ApiClient
    {
        private readonly HttpClient _httpClient;

        public ApiClient(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        // GET - Backward-compatible overload
        public Task<T?> GetAsync<T>(
            string endpoint,
            CancellationToken cancellationToken = default)
            where T : class
        {
            return GetAsync<T>(endpoint, null, cancellationToken);
        }

        // GET - With JWT
        public async Task<T?> GetAsync<T>(
            string endpoint,
            string? accessToken,
            CancellationToken cancellationToken = default)
            where T : class
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get, endpoint);

            AddAuthorizationHeader(request, accessToken);

            using var response = await _httpClient.SendAsync(
                request, cancellationToken);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<T>(
                cancellationToken);
        }

        // POST - Backward-compatible overload
        public Task<TResponse?> PostAsync<TRequest, TResponse>(
            string endpoint,
            TRequest data,
            CancellationToken cancellationToken = default)
            where TResponse : class
        {
            return PostAsync<TRequest, TResponse>(
                endpoint, data, null, cancellationToken);
        }

        // POST - With JWT
        public async Task<TResponse?> PostAsync<TRequest, TResponse>(
            string endpoint,
            TRequest data,
            string? accessToken,
            CancellationToken cancellationToken = default)
            where TResponse : class
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(data)
            };

            AddAuthorizationHeader(request, accessToken);

            using var response = await _httpClient.SendAsync(
                request, cancellationToken);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<TResponse>(
                cancellationToken);
        }

        // PUT - Backward-compatible overload
        public Task<TResponse?> PutAsync<TRequest, TResponse>(
            string endpoint,
            TRequest data,
            CancellationToken cancellationToken = default)
            where TResponse : class
        {
            return PutAsync<TRequest, TResponse>(
                endpoint, data, null, cancellationToken);
        }

        // PUT - With JWT
        public async Task<TResponse?> PutAsync<TRequest, TResponse>(
            string endpoint,
            TRequest data,
            string? accessToken,
            CancellationToken cancellationToken = default)
            where TResponse : class
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Put, endpoint)
            {
                Content = JsonContent.Create(data)
            };

            AddAuthorizationHeader(request, accessToken);

            using var response = await _httpClient.SendAsync(
                request, cancellationToken);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<TResponse>(
                cancellationToken);
        }

        // DELETE - Backward-compatible overload
        public Task DeleteAsync(
            string endpoint,
            CancellationToken cancellationToken = default)
        {
            return DeleteAsync(endpoint, null, cancellationToken);
        }

        // DELETE - With JWT
        public async Task DeleteAsync(
            string endpoint,
            string? accessToken,
            CancellationToken cancellationToken = default)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Delete, endpoint);

            AddAuthorizationHeader(request, accessToken);

            using var response = await _httpClient.SendAsync(
                request, cancellationToken);

            response.EnsureSuccessStatusCode();
        }

        // Shared JWT helper
        private static void AddAuthorizationHeader(
            HttpRequestMessage request,
            string? accessToken)
        {
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                request.Headers.Authorization =
                    new AuthenticationHeaderValue(
                        "Bearer", accessToken);
            }
        }

        // POST - No response body
        public async Task PostNoContentAsync<TRequest>(
            string endpoint,
            TRequest data,
            string? accessToken = null,
            CancellationToken cancellationToken = default)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(data)
            };

            AddAuthorizationHeader(request, accessToken);

            using var response = await _httpClient.SendAsync(
                request, cancellationToken);

            response.EnsureSuccessStatusCode();
        }

        // PUT - No response body
        public async Task PutNoContentAsync<TRequest>(
            string endpoint,
            TRequest data,
            string? accessToken = null,
            CancellationToken cancellationToken = default)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Put, endpoint)
            {
                Content = JsonContent.Create(data)
            };

            AddAuthorizationHeader(request, accessToken);

            using var response = await _httpClient.SendAsync(
                request, cancellationToken);

            response.EnsureSuccessStatusCode();
        }
    }
}
