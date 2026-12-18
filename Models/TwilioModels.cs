namespace SalesmessageExporter.Models
{
    public class TwilioPhoneNumber
    {
        public string Sid         { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        public string FriendlyName{ get; set; } = "";
    }

    public class TwilioMessage
    {
        public string Sid       { get; set; } = "";
        public string Direction { get; set; } = ""; // inbound | outbound-api | outbound-reply
        public string From      { get; set; } = "";
        public string To        { get; set; } = "";
        public string Body      { get; set; } = "";
        public string DateSent  { get; set; } = "";
        public string Status    { get; set; } = "";
        public int    NumMedia  { get; set; }
        public string Price        { get; set; } = "";
        public string ErrorCode    { get; set; } = "";
        public string ErrorMessage { get; set; } = "";
    }

    public class TwilioCall
    {
        public string Sid       { get; set; } = "";
        public string Direction { get; set; } = ""; // inbound | outbound-api | outbound-dial
        public string From      { get; set; } = "";
        public string To        { get; set; } = "";
        public string Status    { get; set; } = ""; // completed | busy | failed | no-answer | canceled
        public string StartTime { get; set; } = "";
        public string EndTime   { get; set; } = "";
        public int    Duration  { get; set; }
        public string Price     { get; set; } = "";
    }

    public class TwilioNumberSummary
    {
        public string OurNumber            { get; set; } = "";
        public int    TotalMessages        { get; set; }
        public int    InboundMessages      { get; set; }
        public int    OutboundMessages     { get; set; }
        public int    SmsCount             { get; set; }
        public int    MmsCount             { get; set; }
        public double AvgResponseTimeMin   { get; set; }
        public int    TotalCalls           { get; set; }
        public int    InboundCalls         { get; set; }
        public int    OutboundCalls        { get; set; }
        public int    AnsweredCalls        { get; set; }
        public int    MissedCalls          { get; set; }
        public double AvgCallDurationSec   { get; set; }
    }
}
