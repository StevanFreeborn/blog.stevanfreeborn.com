using System.Text.Json.Serialization.Metadata;

namespace Blog.Cli.AtProto;

public interface IAtProtoClient
{
  Task<CreateSessionResponse> CreateSessionAsync(
    string pdsUrl,
    string identifier,
    string appPassword,
    CancellationToken cancellationToken = default
  );

  Task<List<RecordEntry<TRecord>>> ListRecordsAsync<TRecord>(
    string pdsUrl,
    string repo,
    string collection,
    JsonTypeInfo<ListRecordsResponse<TRecord>> responseTypeInfo,
    CancellationToken cancellationToken = default
  );

  Task<PutRecordResponse> PutRecordAsync<TRecord>(
    string pdsUrl,
    string accessJwt,
    PutRecordRequest<TRecord> request,
    JsonTypeInfo<PutRecordRequest<TRecord>> requestTypeInfo,
    CancellationToken cancellationToken = default
  );

  Task<BlobRef> UploadBlobAsync(
    string pdsUrl,
    string accessJwt,
    byte[] data,
    string mimeType,
    CancellationToken cancellationToken = default
  );
}