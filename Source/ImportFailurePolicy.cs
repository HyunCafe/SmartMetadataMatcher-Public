using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;

namespace SmartMetadataMatcher
{
    // Only explicitly identified pre-write item failures may continue. Unknown
    // exceptions, authorization violations and all writer errors remain fatal.
    internal sealed class ImportItemUnavailableException : InvalidOperationException
    {
        internal ImportItemUnavailableException(string message) : base(message) { }
    }

    // A failure at the shared commit boundary is not evidence of rollback.
    internal sealed class ImportWriteOutcomeUnknownException : InvalidOperationException
    {
        internal ImportWriteOutcomeUnknownException(string message,Exception inner) : base(message,inner) { }
    }

    internal sealed class ArtworkUnavailableException : InvalidOperationException
    {
        internal ArtworkUnavailableException(string message) : base(message) { }
    }

    internal static class ImportFailurePolicy
    {
        internal static bool CanContinue(string dataPath, Exception error)
        {
            if (!(error is ImportItemUnavailableException)) return false;
            try
            {
                var journal = new EnrichmentJournal(dataPath);
                return CatalogRecoveryConsistency.Inspect(journal.MediaStaging.AllStages(),
                    journal.AllEntries()).AllowsWrites;
            }
            catch (Exception) { return false; } // unreadable recovery state is not safe
        }

        // Once Prepare was attempted, even a thrown flush may have persisted P.
        // Preserve the open stage and its media for recovery instead of deleting it.
        internal static bool MayCleanStage(bool prepareAttempted, bool abandonAttempted,
            bool mediaUncertain, bool sharedWriteAttempted)
        {
            return !prepareAttempted && !abandonAttempted && !mediaUncertain && !sharedWriteAttempted;
        }

        // Downloads only: no database or journal mutation inside this delegate.
        // A linked deadline also covers streaming the response body.
        internal static byte[] OptionalArtwork(string slot, Func<CancellationToken,byte[]> download,
            CancellationToken token, ICollection<string> omitted)
        {
            token.ThrowIfCancellationRequested();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(25));
                try
                {
                    var bytes = download(deadline.Token);
                    deadline.Token.ThrowIfCancellationRequested();
                    if (!MetadataPlan.LooksLikeJpeg(bytes))
                        throw new InvalidDataException("Invalid JPEG.");
                    return bytes;
                }
                catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); }
                catch (ArtworkUnavailableException) { }
                catch (HttpRequestException) { }
                catch (InvalidDataException) { }
                catch (IOException) { }
                token.ThrowIfCancellationRequested();
                omitted.Add(slot);
                return null;
            }
        }
    }
}
