
using System.Text.Json.Serialization;

namespace apiBukLitoprocess.payloads;

public class WebhookPayload
{
        [JsonPropertyName("data")]
        public required WebhookPayloadBody Data { get; set; }


        public override string ToString()
        {
            return $"EventType: {Data.EventType}, Date: {Data.Date}, TenantUrl: {Data.TenantUrl}, EmployeeId: {Data.EmployeeId}, EmploymentStatus: {Data.EmploymentStatus}";
        }
}
