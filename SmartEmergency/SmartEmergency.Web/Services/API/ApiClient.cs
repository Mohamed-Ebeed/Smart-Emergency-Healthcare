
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

        public async Task<T?> GetAsync<T>(
            string endpoint,
            string? accessToken = null,
            CancellationToken cancellationToken = default)
            where T : class
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                endpoint);

            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", accessToken);
            }

            var response = await _httpClient.SendAsync(
                request,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<T>(
                cancellationToken);
        }

        public async Task<TResponse?> PostAsync<TRequest, TResponse>(
            string endpoint,
            TRequest data,
            string? accessToken = null,
            CancellationToken cancellationToken = default)
            where TResponse : class
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                endpoint)
            {
                Content = JsonContent.Create(data)
            };

            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", accessToken);
            }

            var response = await _httpClient.SendAsync(
                request,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<TResponse>(
                cancellationToken);
        }

        public async Task<TResponse?> PutAsync<TRequest, TResponse>(
            string endpoint,
            TRequest data,
            CancellationToken cancellationToken = default)
            where TResponse : class
        {
            var response = await _httpClient.PutAsJsonAsync(
                endpoint,
                data,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<TResponse>(
                cancellationToken);
        }

        public async Task DeleteAsync(
            string endpoint,
            CancellationToken cancellationToken = default)
        {
            var response = await _httpClient.DeleteAsync(
                endpoint,
                cancellationToken);

            response.EnsureSuccessStatusCode();
        }
    }
}
