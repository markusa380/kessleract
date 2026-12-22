using System;
using System.Collections;
using System.Text;
using Google.Protobuf;
using UnityEngine.Networking;

namespace Kessleract {

    class Request {
        public static IEnumerator UploadVesselCoroutine(
          Pb.UploadRequest requestBody,
          Action<Pb.UploadResponse> onSuccess,
          Action<string> onFailure
        ) {
            return Post("/upload", requestBody, Pb.UploadResponse.Parser, onSuccess, onFailure);
        }

        public static IEnumerator DownloadVesselCoroutine(
          Pb.DownloadRequest requestBody,
          Action<Pb.DownloadResponse> onSuccess,
          Action<string> onFailure
        ) {
            return Post("/download", requestBody, Pb.DownloadResponse.Parser, onSuccess, onFailure);
        }

        public static IEnumerator GetVesselInfoCoroutine(
          Pb.VesselInfoRequest requestBody,
          Action<Pb.VesselInfoResponse> onSuccess,
          Action<string> onFailure
        ) {
            return Post("/vesselinfo", requestBody, Pb.VesselInfoResponse.Parser, onSuccess, onFailure);
        }

        public static IEnumerator VoteCoroutine(
          Pb.VoteRequest requestBody,
          Action<Pb.VoteResponse> onSuccess,
          Action<string> onFailure
        ) {
            return Post("/vote", requestBody, Pb.VoteResponse.Parser, onSuccess, onFailure);
        }

        private static IEnumerator Post<TResponse>(
          string path,
          IMessage requestBody,
          MessageParser<TResponse> responseParser,
          Action<TResponse> onSuccess,
          Action<string> onFailure
        ) where TResponse : IMessage<TResponse> {
            var request = CreateRequest(path, requestBody, out var failure);
            if (request != null) {
                yield return request.SendWebRequest();
                failure = FailureMessage(request);
            }
            var response = failure == null ? ParseResponse(responseParser, request.downloadHandler.text, out failure) : default(TResponse);
            if (failure != null) {
                Log.Info($"Request to {path} failed: {failure}");
                onFailure.Invoke(failure);
                yield break;
            }
            onSuccess.Invoke(response);
        }

        private static TResponse ParseResponse<TResponse>(MessageParser<TResponse> parser, string json, out string failure) where TResponse : IMessage<TResponse> {
            failure = null;
            try {
                return parser.ParseJson(json);
            }
            catch (Exception e) {
                failure = $"Invalid response: {e.Message}";
                return default(TResponse);
            }
        }

        private static UnityWebRequest CreateRequest(string path, IMessage requestBody, out string failure) {
            failure = null;
            try {
                var request = new UnityWebRequest(KessleractConfig.Instance.ServerUrl + path, "POST") {
                    uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonFormatter.Default.Format(requestBody))),
                    downloadHandler = new DownloadHandlerBuffer()
                };
                request.SetRequestHeader("Content-Type", "application/json");
                return request;
            }
            catch (Exception e) {
                failure = e.Message;
                return null;
            }
        }

        private static string FailureMessage(UnityWebRequest request) {
            if (request.isNetworkError) {
                return request.error;
            }
            if (request.responseCode != 200) {
                var body = request.downloadHandler.text;
                return string.IsNullOrEmpty(body) ? $"HTTP {request.responseCode}" : body;
            }
            return null;
        }
    }
}
