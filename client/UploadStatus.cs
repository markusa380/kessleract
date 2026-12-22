using System;

namespace Kessleract {
    public abstract class UploadStatus {
        public readonly DateTime Time = DateTime.UtcNow;

        private UploadStatus() { }

        public sealed class Succeeded : UploadStatus { }

        public sealed class Failed : UploadStatus {
            public readonly string Message;

            public Failed(string message) {
                Message = message;
            }
        }

        public sealed class Skipped : UploadStatus {
            public readonly Vessel.Situations Situation;

            public Skipped(Vessel.Situations situation) {
                Situation = situation;
            }
        }
    }
}
