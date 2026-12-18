using System.Text;
using SalesmessageExporter.Models;

namespace SalesmessageExporter.Services
{
    public class TwilioExportService
    {
        private readonly TwilioApiService _api;
        private readonly TimeZoneInfo _tz;

        private static readonly string ExportRoot =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Salesmsg");

        public TwilioExportService(TwilioApiService api, TimeZoneInfo tz)
        {
            _api = api;
            _tz = tz;
        }

        public async Task ExportAsync(
            string orgName,
            List<string>? specificNumbers, // null = all numbers
            string? fromDate = null)
        {
            Console.WriteLine();
            Console.WriteLine("Fetching phone numbers on account...");

            List<TwilioPhoneNumber> allNumbers = await _api.GetPhoneNumbersAsync();

            List<TwilioPhoneNumber> numbers = specificNumbers != null
                ? allNumbers.Where(n => specificNumbers.Contains(n.PhoneNumber)).ToList()
                : allNumbers;

            if (numbers.Count == 0)
            {
                Console.WriteLine("No matching numbers found on this account.");
                return;
            }

            Console.WriteLine($"Found {numbers.Count} number(s) to export.");
            if (!string.IsNullOrEmpty(fromDate))
                Console.WriteLine($"Date filter: since {fromDate} (UTC)");
            Console.WriteLine();

            string orgFolder = GetOrgFolder(orgName);
            var summaries = new List<TwilioNumberSummary>();

            foreach (TwilioPhoneNumber number in numbers)
            {
                Console.WriteLine($"--- {number.PhoneNumber} ({number.FriendlyName}) ---");

                string numFolder = GetNumberFolder(orgName, number.PhoneNumber);

                // ---- Messages ----
                Console.Write("  Fetching inbound messages...");
                List<TwilioMessage> inbound =
                    await _api.GetAllMessagesForNumberAsync(number.PhoneNumber, "inbound", fromDate);
                Console.WriteLine($" {inbound.Count}");

                Console.Write("  Fetching outbound messages...");
                List<TwilioMessage> outbound =
                    await _api.GetAllMessagesForNumberAsync(number.PhoneNumber, "outbound", fromDate);
                Console.WriteLine($" {outbound.Count}");

                List<TwilioMessage> allMessages = inbound.Concat(outbound)
                    .OrderBy(m => ParseDate(m.DateSent))
                    .ToList();

                WriteMessagesCsv(allMessages, numFolder);
                Console.WriteLine($"  Messages saved — {allMessages.Count} total.");

                // ---- Calls ----
                var inboundCalls  = new List<TwilioCall>();
                var outboundCalls = new List<TwilioCall>();

                try
                {
                    Console.Write("  Fetching inbound calls...");
                    inboundCalls = await _api.GetAllCallsForNumberAsync(number.PhoneNumber, "inbound", fromDate);
                    Console.WriteLine($" {inboundCalls.Count}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"\n  Inbound calls unavailable: {ex.Message}");
                }

                try
                {
                    Console.Write("  Fetching outbound calls...");
                    outboundCalls = await _api.GetAllCallsForNumberAsync(number.PhoneNumber, "outbound", fromDate);
                    Console.WriteLine($" {outboundCalls.Count}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"\n  Outbound calls unavailable: {ex.Message}");
                }

                List<TwilioCall> allCalls = inboundCalls.Concat(outboundCalls)
                    .OrderBy(c => ParseDate(c.StartTime))
                    .ToList();

                if (allCalls.Count > 0)
                {
                    WriteCallsCsv(allCalls, numFolder);
                    Console.WriteLine($"  Calls saved — {allCalls.Count} total.");
                }
                else
                {
                    Console.WriteLine("  No calls saved.");
                }

                // ---- Summary stats for this number ----
                TwilioNumberSummary summary = BuildSummary(number.PhoneNumber, allMessages, allCalls);
                summaries.Add(summary);

                Console.WriteLine($"  Avg response time: {summary.AvgResponseTimeMin:F1} min");
                Console.WriteLine($"  Answered/missed calls: {summary.AnsweredCalls}/{summary.MissedCalls}");
                Console.WriteLine();
            }

            WriteSummaryCsv(summaries, orgFolder);
            Console.WriteLine($"Summary saved to {orgFolder}/Summary.csv");
            Console.WriteLine();
            Console.WriteLine("Twilio export complete.");
        }

        // -------------------------------------------------------
        // CSV writers
        // -------------------------------------------------------

        private void WriteMessagesCsv(List<TwilioMessage> messages, string folder)
        {
            var pub = new StringBuilder();
            var internal_ = new StringBuilder();

            pub.AppendLine("direction,from,to,type,date_sent,status,body,error_code,error_message");
            internal_.AppendLine("flag,direction,from,to,type,date_sent,status,body,error_code,error_message,sid");

            foreach (TwilioMessage m in messages)
            {
                string type = m.NumMedia > 0 ? "mms" : "sms";
                bool failed = m.Status is "failed" or "undelivered";
                string flag = failed ? "FAILED" : "";

                string shared =
                    $"{m.Direction}," +
                    $"{Esc(m.From)}," +
                    $"{Esc(m.To)}," +
                    $"{type}," +
                    $"{Esc(ToLocal(m.DateSent))}," +
                    $"{Esc(m.Status)}," +
                    $"{Esc(m.Body)}," +
                    $"{Esc(m.ErrorCode)}," +
                    $"{Esc(m.ErrorMessage)}";

                pub.AppendLine(shared);
                internal_.AppendLine($"{flag},{shared},{Esc(m.Sid)}");
            }

            File.WriteAllText(Path.Combine(folder, "Messages.csv"), pub.ToString());
            File.WriteAllText(Path.Combine(GetInternalFolder(folder), "Messages_Internal.csv"), internal_.ToString());
        }

        private void WriteCallsCsv(List<TwilioCall> calls, string folder)
        {
            var pub = new StringBuilder();
            var internal_ = new StringBuilder();

            pub.AppendLine("direction,from,to,status,duration_seconds,start_time,end_time");
            internal_.AppendLine("flag,direction,from,to,status,duration_seconds,start_time,end_time,sid");

            foreach (TwilioCall c in calls)
            {
                bool failed = string.Equals(c.Status, "failed", StringComparison.OrdinalIgnoreCase);
                string flag = failed ? "FAILED" : "";

                string shared =
                    $"{c.Direction}," +
                    $"{Esc(c.From)}," +
                    $"{Esc(c.To)}," +
                    $"{Esc(c.Status)}," +
                    $"{c.Duration}," +
                    $"{Esc(ToLocal(c.StartTime))}," +
                    $"{Esc(ToLocal(c.EndTime))}";

                pub.AppendLine(shared);
                internal_.AppendLine($"{flag},{shared},{Esc(c.Sid)}");
            }

            File.WriteAllText(Path.Combine(folder, "Calls.csv"), pub.ToString());
            File.WriteAllText(Path.Combine(GetInternalFolder(folder), "Calls_Internal.csv"), internal_.ToString());
        }

        private static void WriteSummaryCsv(List<TwilioNumberSummary> summaries, string folder)
        {
            var sb = new StringBuilder();
            sb.AppendLine(
                "our_number," +
                "total_messages,inbound_messages,outbound_messages,sms_count,mms_count," +
                "avg_response_time_min," +
                "total_calls,inbound_calls,outbound_calls,answered_calls,missed_calls," +
                "avg_call_duration_sec");

            foreach (TwilioNumberSummary s in summaries)
            {
                sb.AppendLine(
                    $"{Esc(s.OurNumber)}," +
                    $"{s.TotalMessages},{s.InboundMessages},{s.OutboundMessages}," +
                    $"{s.SmsCount},{s.MmsCount}," +
                    $"{s.AvgResponseTimeMin:F1}," +
                    $"{s.TotalCalls},{s.InboundCalls},{s.OutboundCalls}," +
                    $"{s.AnsweredCalls},{s.MissedCalls}," +
                    $"{s.AvgCallDurationSec:F0}");
            }

            // Totals / averages row
            if (summaries.Count > 0)
            {
                double avgResponse = summaries
                    .Where(s => s.AvgResponseTimeMin > 0)
                    .Select(s => s.AvgResponseTimeMin)
                    .DefaultIfEmpty(0)
                    .Average();

                double avgCallDur = summaries
                    .Where(s => s.AvgCallDurationSec > 0)
                    .Select(s => s.AvgCallDurationSec)
                    .DefaultIfEmpty(0)
                    .Average();

                sb.AppendLine(
                    $"TOTAL/AVG," +
                    $"{summaries.Sum(s => s.TotalMessages)}," +
                    $"{summaries.Sum(s => s.InboundMessages)}," +
                    $"{summaries.Sum(s => s.OutboundMessages)}," +
                    $"{summaries.Sum(s => s.SmsCount)}," +
                    $"{summaries.Sum(s => s.MmsCount)}," +
                    $"{avgResponse:F1}," +
                    $"{summaries.Sum(s => s.TotalCalls)}," +
                    $"{summaries.Sum(s => s.InboundCalls)}," +
                    $"{summaries.Sum(s => s.OutboundCalls)}," +
                    $"{summaries.Sum(s => s.AnsweredCalls)}," +
                    $"{summaries.Sum(s => s.MissedCalls)}," +
                    $"{avgCallDur:F0}");
            }

            File.WriteAllText(Path.Combine(folder, "Summary.csv"), sb.ToString());
        }

        // -------------------------------------------------------
        // Summary calculation
        // -------------------------------------------------------

        private static TwilioNumberSummary BuildSummary(
            string ourNumber,
            List<TwilioMessage> messages,
            List<TwilioCall> calls)
        {
            var summary = new TwilioNumberSummary { OurNumber = ourNumber };

            // Message stats
            summary.TotalMessages    = messages.Count;
            summary.InboundMessages  = messages.Count(m => m.Direction == "inbound");
            summary.OutboundMessages = messages.Count(m => m.Direction != "inbound");
            summary.MmsCount         = messages.Count(m => m.NumMedia > 0);
            summary.SmsCount         = summary.TotalMessages - summary.MmsCount;
            summary.AvgResponseTimeMin = CalculateAvgResponseMinutes(messages, ourNumber);

            // Call stats
            summary.TotalCalls    = calls.Count;
            summary.InboundCalls  = calls.Count(c => c.Direction == "inbound");
            summary.OutboundCalls = calls.Count(c => c.Direction != "inbound");
            summary.AnsweredCalls = calls.Count(c =>
                string.Equals(c.Status, "completed", StringComparison.OrdinalIgnoreCase));
            summary.MissedCalls   = calls.Count(c =>
                string.Equals(c.Status, "no-answer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.Status, "busy",      StringComparison.OrdinalIgnoreCase));

            var answeredDurations = calls
                .Where(c => string.Equals(c.Status, "completed", StringComparison.OrdinalIgnoreCase)
                         && c.Duration > 0)
                .Select(c => (double)c.Duration)
                .ToList();

            summary.AvgCallDurationSec = answeredDurations.Count > 0
                ? answeredDurations.Average() : 0;

            return summary;
        }

        // Time from inbound to next outbound reply per customer number, averaged
        private static double CalculateAvgResponseMinutes(List<TwilioMessage> messages, string ourNumber)
        {
            var responseTimes = new List<double>();

            // Group by customer number (the number that isn't ours)
            var byCustomer = messages
                .GroupBy(m => m.Direction == "inbound" ? m.From : m.To)
                .Where(g => !string.IsNullOrEmpty(g.Key) && g.Key != ourNumber);

            foreach (var group in byCustomer)
            {
                List<TwilioMessage> sorted = group
                    .OrderBy(m => ParseDate(m.DateSent))
                    .ToList();

                DateTime? inboundAt = null;

                foreach (TwilioMessage msg in sorted)
                {
                    if (msg.Direction == "inbound")
                    {
                        inboundAt = ParseDate(msg.DateSent);
                    }
                    else if (inboundAt.HasValue)
                    {
                        DateTime repliedAt = ParseDate(msg.DateSent);
                        if (repliedAt > inboundAt.Value)
                            responseTimes.Add((repliedAt - inboundAt.Value).TotalMinutes);
                        inboundAt = null;
                    }
                }
            }

            return responseTimes.Count > 0 ? responseTimes.Average() : 0;
        }

        // -------------------------------------------------------
        // Helpers
        // -------------------------------------------------------

        private static DateTime ParseDate(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return DateTime.MinValue;
            return DateTime.TryParse(raw, out DateTime dt) ? dt.ToUniversalTime() : DateTime.MinValue;
        }

        private string ToLocal(string raw)
        {
            DateTime utc = ParseDate(raw);
            if (utc == DateTime.MinValue) return raw;
            DateTime local = TimeZoneInfo.ConvertTimeFromUtc(utc, _tz);
            return local.ToString("yyyy-MM-dd HH:mm:ss");
        }

        private static string Esc(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
                return $"\"{value.Replace("\"", "\"\"")}\"";
            return value;
        }

        private static string GetOrgFolder(string orgName)
        {
            string folder = Path.Combine(ExportRoot, Sanitize(orgName));
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static string GetNumberFolder(string orgName, string phoneNumber)
        {
            // Strip leading + for folder name: +15551234567 → 15551234567
            string folderName = phoneNumber.TrimStart('+');
            string folder = Path.Combine(GetOrgFolder(orgName), folderName);
            Directory.CreateDirectory(folder);
            return folder;
        }

        // Maps a number subfolder to its counterpart under {OrgName}_Internal
        // e.g. ~/Salesmsg/Acme/15551234567 → ~/Salesmsg/Acme_Internal/15551234567
        private static string GetInternalFolder(string numberFolder)
        {
            string parent = Path.GetDirectoryName(numberFolder)!;
            string internalParent = parent + "_Internal";
            string subfolder = Path.GetFileName(numberFolder);
            string folder = Path.Combine(internalParent, subfolder);
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static string Sanitize(string name) =>
            System.Text.RegularExpressions.Regex.Replace(name, @"[^\w\d\-]", "");
    }
}
