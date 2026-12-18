using SalesmessageExporter.Services;

namespace SalesmessageExporter
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            // Dev mode: dotnet run -- --dev --inbox 263742 --days 3 --org TestOrg
            if (args.Contains("--dev"))
            {
                await RunDevModeAsync(args);
                return;
            }

            Console.WriteLine("=== Salesmessage Export Tool ===");
            Console.WriteLine("Select mode:");
            Console.WriteLine("1. Salesmessage");
            Console.WriteLine("2. Twilio");
            Console.Write("> ");

            string modeChoice = (Console.ReadLine() ?? "").Trim();

            if (modeChoice == "2")
            {
                await RunTwilioModeAsync();
                return;
            }

            var menuService = new MenuService();

            var (apiService, exportService) =
                await GetValidatedServicesAsync(menuService);

            using var _ = apiService;

            bool running = true;

            while (running)
            {
                Console.WriteLine();
                Console.WriteLine("=== Salesmessage Export Tool ===");
                Console.WriteLine("1. Export Single Inbox Conversations (requires inbox ID)");
                Console.WriteLine("2. Export Messages (all inboxes)");
                Console.WriteLine("3. Generate Credit Report");
                Console.WriteLine("4. Export Members");
                Console.WriteLine("5. Export Call History");
                Console.WriteLine("6. Change PAT");
                Console.WriteLine("7. Exit");
                Console.WriteLine();
                Console.Write("Select option: ");

                string choice = Console.ReadLine() ?? "";

                switch (choice)
                {
                    // ---------------------------------
                    // EXPORT INBOX CONVERSATIONS
                    // ---------------------------------
                    case "1":
                        {
                            int inboxId =
                                menuService.GetInboxId();

                            string orgName =
                                menuService.GetOrganizationName();

                            int startPage =
                                menuService.GetStartPage(1);

                            int startOffset = 0;

                            Console.WriteLine();
                            Console.WriteLine(
                                $"Starting export for: {orgName}");

                            Console.WriteLine(
                                $"Inbox ID: {inboxId}");

                            Console.WriteLine(
                                $"Start Page: {startPage}");

                            Console.WriteLine();

                            await exportService.ExportInboxAsync(
                                inboxId,
                                orgName,
                                startOffset,
                                startPage);

                            break;
                        }

                    // ---------------------------------
                    // EXPORT MESSAGES
                    // ---------------------------------
                    case "2":
                        {
                            bool messagesMenu = true;

                            while (messagesMenu)
                            {
                                Console.WriteLine();
                                Console.WriteLine(
                                    "=== Export Messages ===");

                                Console.WriteLine(
                                    "1. Export Messages By Conversation ID");

                                Console.WriteLine(
                                    "2. Export All Messages From Account");

                                Console.WriteLine(
                                    "3. Back");

                                Console.WriteLine();

                                Console.Write(
                                    "Select option: ");

                                string messageChoice =
                                    Console.ReadLine() ?? "";

                                switch (messageChoice)
                                {
                                    // ---------------------------------
                                    // EXPORT BY CONVERSATION ID
                                    // ---------------------------------
                                    case "1":
                                        {
                                            List<long> conversationIds =
                                                menuService.GetConversationIds();

                                            string orgName =
                                                menuService.GetOrganizationName();

                                            await exportService
                                                .ExportConversationListAsync(
                                                    conversationIds,
                                                    orgName);

                                            break;
                                        }

                                    // ---------------------------------
                                    // EXPORT ENTIRE ACCOUNT
                                    // No inbox ID needed — fetches all inboxes automatically
                                    // ---------------------------------
                                    case "2":
                                        {
                                            string orgName =
                                                menuService.GetOrganizationName();

                                            string? fromDate =
                                                menuService.GetDateRangeOption();

                                            await exportService
                                                .ExportFullConversationHistoryAsync(
                                                    orgName,
                                                    fromDate: fromDate);

                                            break;
                                        }

                                    case "3":
                                        {
                                            messagesMenu = false;
                                            break;
                                        }

                                    default:
                                        {
                                            Console.WriteLine(
                                                "Invalid option.");
                                            break;
                                        }
                                }
                            }

                            break;
                        }

                    // ---------------------------------
                    // GENERATE CREDIT REPORT
                    // ---------------------------------
                    case "3":
                        {
                            string orgName =
                                menuService.GetOrganizationName();

                            await exportService
                                .GenerateCreditReportAsync(orgName);

                            break;
                        }

                    // ---------------------------------
                    // EXPORT MEMBERS
                    // ---------------------------------
                    case "4":
                        {
                            string orgName =
                                menuService.GetOrganizationName();

                            await exportService
                                .ExportMembersAsync(orgName);

                            break;
                        }

                    // ---------------------------------
                    // EXPORT CALL HISTORY
                    // ---------------------------------
                    case "5":
                        {
                            string orgName =
                                menuService.GetOrganizationName();

                            string? fromDate =
                                menuService.GetDateRangeOption();

                            await exportService
                                .ExportCallHistoryAsync(orgName, fromDate);

                            break;
                        }

                    // ---------------------------------
                    // CHANGE PAT
                    // ---------------------------------
                    case "6":
                        {
                            apiService.Dispose();
                            (apiService, exportService) =
                                await GetValidatedServicesAsync(menuService);

                            break;
                        }

                    // ---------------------------------
                    // EXIT
                    // ---------------------------------
                    case "7":
                        {
                            running = false;
                            break;
                        }

                    default:
                        {
                            Console.WriteLine(
                                "Invalid option.");
                            break;
                        }
                }
            }
        }

        static async Task RunTwilioModeAsync()
        {
            Console.WriteLine();
            Console.WriteLine("=== Twilio Export ===");

            TwilioApiService? twilioApi = null;

            Console.WriteLine();
            Console.WriteLine("Enter Twilio Account SID (starts with AC):");
            Console.Write("> ");
            string accountSid = (Console.ReadLine() ?? "").Trim();

            while (twilioApi == null)
            {
                Console.WriteLine();
                Console.WriteLine("Enter Auth Token or API Key SID (starts with SK):");
                Console.Write("> ");
                string credential = (Console.ReadLine() ?? "").Trim();

                string apiUser;
                string apiPass;

                if (credential.StartsWith("SK", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Enter API Secret:");
                    Console.Write("> ");
                    string secret = (Console.ReadLine() ?? "").Trim();
                    apiUser = credential; // SK... is the username
                    apiPass = secret;
                }
                else
                {
                    apiUser = accountSid; // Auth Token uses Account SID as username
                    apiPass = credential;
                }

                Console.Write("Validating credentials...");
                var candidate = new TwilioApiService(accountSid, apiUser, apiPass);
                bool valid = await candidate.ValidateAsync();

                if (!valid)
                {
                    Console.WriteLine(" Invalid — re-enter your key/token and try again.");
                    continue;
                }

                Console.WriteLine(" Valid.");
                twilioApi = candidate;
            }

            Console.WriteLine();
            Console.WriteLine("Enter Organization Name (used for folder name):");
            Console.Write("> ");
            string orgName = (Console.ReadLine() ?? "").Trim();

            // Date range and timezone
            var menuService = new MenuService();
            string? fromDate = menuService.GetDateRangeOption();
            TimeZoneInfo tz = menuService.GetTimezone();

            // Number selection
            Console.WriteLine();
            Console.WriteLine("Select numbers to export:");
            Console.WriteLine("1. All numbers on account");
            Console.WriteLine("2. Specific numbers");
            Console.Write("> ");

            List<string>? specificNumbers = null;

            if ((Console.ReadLine() ?? "").Trim() == "2")
            {
                Console.WriteLine("Enter numbers in E.164 format, comma-separated (e.g. +15551234567, +15559876543):");
                Console.Write("> ");
                string input = Console.ReadLine() ?? "";
                specificNumbers = input
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(n => n.Trim())
                    .Where(n => n.StartsWith("+"))
                    .ToList();

                Console.WriteLine($"Selected: {string.Join(", ", specificNumbers)}");
            }

            var twilioExport = new TwilioExportService(twilioApi, tz);
            await twilioExport.ExportAsync(orgName, specificNumbers, fromDate);
        }

        static async Task RunDevModeAsync(string[] args)
        {
            Console.WriteLine("=== DEV MODE ===");

            int? inboxId = ParseIntArg(args, "--inbox");
            int  days    = ParseIntArg(args, "--days") ?? 3;
            string org   = ParseStringArg(args, "--org") ?? "DevTest";
            string fromDate = DateTime.UtcNow.AddDays(-days).ToString("yyyy-MM-dd");

            Console.WriteLine($"Inbox:     {(inboxId.HasValue ? inboxId.Value.ToString() : "all")}");
            Console.WriteLine($"Days:      {days}  (since {fromDate})");
            Console.WriteLine($"Org:       {org}");
            Console.WriteLine();

            var menuService = new MenuService();
            var (devApi, exportService) = await GetValidatedServicesAsync(menuService);

            using var _ = devApi;

            await exportService.ExportFullConversationHistoryAsync(org, inboxId, fromDate);
        }

        static int? ParseIntArg(string[] args, string flag)
        {
            int idx = Array.IndexOf(args, flag);
            if (idx >= 0 && idx + 1 < args.Length &&
                int.TryParse(args[idx + 1], out int val))
                return val;
            return null;
        }

        static string? ParseStringArg(string[] args, string flag)
        {
            int idx = Array.IndexOf(args, flag);
            if (idx >= 0 && idx + 1 < args.Length)
                return args[idx + 1];
            return null;
        }

        // Prompts for a PAT and loops until a valid one is provided
        static async Task<(SalesmessageApiService, ExportService)>
            GetValidatedServicesAsync(MenuService menuService)
        {
            while (true)
            {
                string pat = menuService.GetPat();

                var apiService =
                    new SalesmessageApiService(pat);

                Console.Write("Validating PAT...");

                bool valid =
                    await apiService.ValidatePATAsync();

                if (valid)
                {
                    Console.WriteLine(" Valid.");

                    return (apiService, new ExportService(apiService));
                }

                Console.WriteLine(
                    " Invalid — PAT not recognised or expired. Try again.");
            }
        }
    }
}
