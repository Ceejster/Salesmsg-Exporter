using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SalesmessageExporter.Models;

namespace SalesmessageExporter.Services
{
    public class TwilioApiService
    {
        private readonly HttpClient _httpClient;
        private readonly string _accountSid;
        private const string TwilioBase = "https://api.twilio.com";

        // Auth Token auth:  accountSid=AC..., apiUser=AC..., apiPass=AuthToken
        // API Key auth:     accountSid=AC..., apiUser=SK..., apiPass=APISecret
        public TwilioApiService(string accountSid, string apiUser, string apiPass)
        {
            _accountSid = accountSid;

            _httpClient = new HttpClient();
            _httpClient.Timeout = TimeSpan.FromSeconds(60);

            string credentials = Convert.ToBase64String(
                Encoding.ASCII.GetBytes($"{apiUser}:{apiPass}"));

            _httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Basic", credentials);
        }

        public async Task<bool> ValidateAsync()
        {
            try
            {
                // Use IncomingPhoneNumbers — accessible with standard read-only API keys
                string url = $"{TwilioBase}/2010-04-01/Accounts/{_accountSid}/IncomingPhoneNumbers.json?PageSize=1";
                HttpResponseMessage response = await _httpClient.GetAsync(url);

                if (!response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"\n  HTTP {(int)response.StatusCode}: {body}");
                }

                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\n  Error: {ex.Message}");
                return false;
            }
        }

        // Returns all Twilio numbers provisioned on the account
        public async Task<List<TwilioPhoneNumber>> GetPhoneNumbersAsync()
        {
            var numbers = new List<TwilioPhoneNumber>();
            string? nextUri = $"{TwilioBase}/2010-04-01/Accounts/{_accountSid}/IncomingPhoneNumbers.json?PageSize=1000";

            while (nextUri != null)
            {
                string json = await ExecuteWithRetryAsync(() => _httpClient.GetAsync(nextUri));
                using JsonDocument doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("incoming_phone_numbers", out JsonElement list))
                {
                    foreach (JsonElement el in list.EnumerateArray())
                    {
                        numbers.Add(new TwilioPhoneNumber
                        {
                            Sid          = GetStr(el, "sid"),
                            PhoneNumber  = GetStr(el, "phone_number"),
                            FriendlyName = GetStr(el, "friendly_name")
                        });
                    }
                }

                nextUri = GetNextUri(doc);
            }

            return numbers;
        }

        // Fetches all messages To or From a given number, newest-first
        public async Task<List<TwilioMessage>> GetAllMessagesForNumberAsync(
            string phoneNumber,
            string direction, // "inbound" or "outbound"
            string? fromDate = null)
        {
            var messages = new List<TwilioMessage>();

            // inbound: customer → our number (To = our number)
            // outbound: our number → customer (From = our number)
            string filter = direction == "inbound"
                ? $"To={Uri.EscapeDataString(phoneNumber)}"
                : $"From={Uri.EscapeDataString(phoneNumber)}";

            string dateParam = string.IsNullOrEmpty(fromDate)
                ? ""
                : $"&DateSent>={fromDate}";

            string? nextUri =
                $"{TwilioBase}/2010-04-01/Accounts/{_accountSid}/Messages.json" +
                $"?{filter}{dateParam}&PageSize=1000";

            while (nextUri != null)
            {
                string json = await ExecuteWithRetryAsync(() => _httpClient.GetAsync(nextUri));
                using JsonDocument doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("messages", out JsonElement list))
                {
                    foreach (JsonElement el in list.EnumerateArray())
                    {
                        messages.Add(new TwilioMessage
                        {
                            Sid          = GetStr(el, "sid"),
                            Direction    = GetStr(el, "direction"),
                            From         = GetStr(el, "from"),
                            To           = GetStr(el, "to"),
                            Body         = GetStr(el, "body"),
                            DateSent     = GetStr(el, "date_sent"),
                            Status       = GetStr(el, "status"),
                            NumMedia     = int.TryParse(GetStr(el, "num_media"), out int nm) ? nm : 0,
                            Price        = GetStr(el, "price"),
                            ErrorCode    = GetStr(el, "error_code"),
                            ErrorMessage = GetStr(el, "error_message")
                        });
                    }
                }

                nextUri = GetNextUri(doc);
            }

            return messages;
        }

        // Fetches all calls To or From a given number
        public async Task<List<TwilioCall>> GetAllCallsForNumberAsync(
            string phoneNumber,
            string direction, // "inbound" or "outbound"
            string? fromDate = null)
        {
            var calls = new List<TwilioCall>();

            string filter = direction == "inbound"
                ? $"To={Uri.EscapeDataString(phoneNumber)}"
                : $"From={Uri.EscapeDataString(phoneNumber)}";

            string dateParam = string.IsNullOrEmpty(fromDate)
                ? ""
                : $"&StartTime>={fromDate}";

            string? nextUri =
                $"{TwilioBase}/2010-04-01/Accounts/{_accountSid}/Calls.json" +
                $"?{filter}{dateParam}&PageSize=1000";

            while (nextUri != null)
            {
                string json = await ExecuteWithRetryAsync(() => _httpClient.GetAsync(nextUri));
                using JsonDocument doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("calls", out JsonElement list))
                {
                    foreach (JsonElement el in list.EnumerateArray())
                    {
                        calls.Add(new TwilioCall
                        {
                            Sid       = GetStr(el, "sid"),
                            Direction = GetStr(el, "direction"),
                            From      = GetStr(el, "from"),
                            To        = GetStr(el, "to"),
                            Status    = GetStr(el, "status"),
                            StartTime = GetStr(el, "start_time"),
                            EndTime   = GetStr(el, "end_time"),
                            Duration  = int.TryParse(GetStr(el, "duration"), out int d) ? d : 0,
                            Price     = GetStr(el, "price")
                        });
                    }
                }

                nextUri = GetNextUri(doc);
            }

            return calls;
        }

        // Retry on 429 and 5xx; Basic auth never expires so no token refresh needed
        private async Task<string> ExecuteWithRetryAsync(Func<Task<HttpResponseMessage>> call)
        {
            int attempt = 0;
            while (true)
            {
                attempt++;
                HttpResponseMessage response;

                try
                {
                    response = await call();
                }
                catch (Exception ex) when (attempt <= 3)
                {
                    Console.WriteLine($"  Request error (attempt {attempt}/3): {ex.Message}. Retrying in {attempt * 5}s...");
                    await Task.Delay(TimeSpan.FromSeconds(attempt * 5));
                    continue;
                }

                if (response.IsSuccessStatusCode)
                    return await response.Content.ReadAsStringAsync();

                int code = (int)response.StatusCode;

                if (code == 429 && attempt <= 3)
                {
                    Console.WriteLine("  Rate limited (429) — waiting 60s...");
                    await Task.Delay(TimeSpan.FromSeconds(60));
                    continue;
                }

                if (code >= 500 && attempt <= 3)
                {
                    Console.WriteLine($"  Server error {code} (attempt {attempt}/3). Retrying in {attempt * 5}s...");
                    await Task.Delay(TimeSpan.FromSeconds(attempt * 5));
                    continue;
                }

                string body = await response.Content.ReadAsStringAsync();
                throw new HttpRequestException($"Twilio API error {code}: {body}");
            }
        }

        private string? GetNextUri(JsonDocument doc)
        {
            if (!doc.RootElement.TryGetProperty("next_page_uri", out JsonElement el))
                return null;
            if (el.ValueKind == JsonValueKind.Null) return null;
            string? path = el.GetString();
            if (string.IsNullOrEmpty(path)) return null;
            return TwilioBase + path;
        }

        private static string GetStr(JsonElement el, string key)
        {
            if (!el.TryGetProperty(key, out JsonElement prop)) return "";
            return prop.ValueKind == JsonValueKind.Null ? "" : prop.ToString();
        }
    }
}
