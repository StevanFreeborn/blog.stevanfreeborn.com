using System.Text.Json.Serialization;

namespace Blog.Cli.AtProto;

[JsonSourceGenerationOptions(
  PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
  PropertyNameCaseInsensitive = true,
  DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
)]
[JsonSerializable(typeof(CreateSessionRequest))]
[JsonSerializable(typeof(CreateSessionResponse))]
[JsonSerializable(typeof(UploadBlobResponse))]
[JsonSerializable(typeof(PublicationRecord))]
[JsonSerializable(typeof(DocumentRecord))]
[JsonSerializable(typeof(ListRecordsResponse<PublicationRecord>))]
[JsonSerializable(typeof(ListRecordsResponse<DocumentRecord>))]
[JsonSerializable(typeof(PutRecordRequest<PublicationRecord>))]
[JsonSerializable(typeof(PutRecordRequest<DocumentRecord>))]
[JsonSerializable(typeof(PutRecordResponse))]
internal sealed partial class AtProtoJsonContext : JsonSerializerContext
{
}