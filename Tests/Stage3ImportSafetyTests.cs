using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using SmartMetadataMatcher;

internal static class Stage3ImportSafetyTests
{
    private static int checks;
    private static void Check(bool condition,string message)
    {
        checks++;
        if (!condition) throw new Exception("Stage 3 import safety: "+message);
    }
    private sealed class ArtworkHandler : HttpMessageHandler
    {
        internal readonly List<string> Requests=new List<string>();
        internal byte[] ValidImage;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Requests.Add(message.RequestUri.AbsoluteUri);
            HttpResponseMessage response;
            if (message.RequestUri.AbsolutePath.Contains("t_cover_big_2x"))
                response=new HttpResponseMessage(HttpStatusCode.NotFound) {Content=new StringContent("unavailable")};
            else
            {
                var bytes=message.RequestUri.AbsolutePath.Contains("t_thumb")?ValidImage:new byte[128];
                response=new HttpResponseMessage(HttpStatusCode.OK) {Content=new ByteArrayContent(bytes)};
                response.Content.Headers.ContentType=new MediaTypeHeaderValue("image/jpeg");
            }
            return Task.FromResult(response);
        }
    }
    private static void Artwork()
    {
        // The fixture meets the existing signature contract, not a full JPEG decode.
        var image=new byte[128];image[0]=255;image[1]=216;image[126]=255;image[127]=217;
        var h=new ArtworkHandler {ValidImage=image};
        var omitted=new List<string>();
        using(var client=new IgdbReadOnly("sample","example",h))
        {
            var cover=ImportFailurePolicy.OptionalArtwork("cover",ct=>client.DownloadCover("co123",ct),CancellationToken.None,omitted);
            var icon=ImportFailurePolicy.OptionalArtwork("icon",ct=>client.DownloadIcon("co123",ct),CancellationToken.None,omitted);
            var background=ImportFailurePolicy.OptionalArtwork("background",ct=>client.DownloadBackground("sc123",ct),CancellationToken.None,omitted);
            Check(cover==null && icon.SequenceEqual(image) && background==null,"independent cover/invalid background failures preserve valid icon");
            Check(omitted.SequenceEqual(new[]{"cover","background"}) && h.Requests.Count==3,"exact omissions and all three real transport calls");
        }
        var timed=ImportFailurePolicy.OptionalArtwork("icon",ct=>{throw new OperationCanceledException();},CancellationToken.None,omitted);
        Check(timed==null && omitted.Last()=="icon","transport timeout differs from user cancellation");
        bool unexpected=false;
        try {ImportFailurePolicy.OptionalArtwork("cover",ct=>{throw new InvalidOperationException("programming error");},CancellationToken.None,omitted);}
        catch(InvalidOperationException) {unexpected=true;}
        Check(unexpected && omitted.Count==3,"unexpected failure is not swallowed");
        using(var cancellation=new CancellationTokenSource())
        {
            bool canceled=false;
            try {ImportFailurePolicy.OptionalArtwork("background",ct=>{cancellation.Cancel();ct.ThrowIfCancellationRequested();return image;},cancellation.Token,omitted);}
            catch(OperationCanceledException) {canceled=true;}
            Check(canceled && omitted.Count==3,"user cancellation propagates without an omission");
        }
    }
    private static void Journals(string path)
    {
        var recoverable=new ImportItemUnavailableException("provider field changed");
        Check(ImportFailurePolicy.CanContinue(path,recoverable),"known pre-write failure permits next independent game with clean ledgers");
        Check(!ImportFailurePolicy.CanContinue(path,new InvalidOperationException("authorization")),"authorization failure remains fatal even with clean ledgers");
        Check(!ImportFailurePolicy.CanContinue(path,new IOException("journal flush")),"uncertain journal write remains fatal even with clean ledgers");
        Check(!ImportFailurePolicy.CanContinue(path,new ImportWriteOutcomeUnknownException("unknown commit",new IOException())),
            "uncertain commit must not retry even with consistent ledgers");
        var journal=new EnrichmentJournal(path);
        var op=Guid.NewGuid();var game=Guid.NewGuid();
        journal.MediaStaging.Begin(op,game);
        journal.MediaStaging.Track(op,"cover","media/cover.jpg");
        Check(!ImportFailurePolicy.CanContinue(path,recoverable),"unresolved stage blocks otherwise recoverable failure");
        var e=new EnrichmentEntry {OperationId=op,GameId=game,IgdbId=123,ChangedCover=true,BeforeCover="",AfterCover="media/cover.jpg"};
        journal.Prepare(e);
        Check(!ImportFailurePolicy.MayCleanStage(true,false,false,false),"possibly persisted prepare must never allow removal of staged media");
        Check(!ImportFailurePolicy.CanContinue(path,recoverable),"pending P blocks continuation after reopen");
        journal.MediaStaging.HandOff(op);
        journal.Commit(op);
        Check(ImportFailurePolicy.CanContinue(path,recoverable),"committed matching handoff permits another independent item");
        Check(journal.Committed().Single().AfterCover=="media/cover.jpg","committed journal retains exact artwork ownership");
        File.AppendAllText(Path.Combine(path,"media-staging-v1.log"),"broken record\n");
        Check(!ImportFailurePolicy.CanContinue(path,recoverable),"unreadable ledger blocks continuation");
        var badMedia=Path.Combine(path,"media-staging-v1.log");
        File.Delete(badMedia);Directory.CreateDirectory(badMedia);
        Check(!ImportFailurePolicy.CanContinue(path,recoverable),"media ledger directory is not a missing ledger");
        Directory.Delete(badMedia);
        var badFields=Path.Combine(path,"enrichment-journal-v2.log");
        File.Delete(badFields);Directory.CreateDirectory(badFields);
        Check(!ImportFailurePolicy.CanContinue(path,recoverable),"field journal directory is not a missing journal");
    }
    internal static void Run()
    {
        checks=0;
        Artwork();
        Check(ImportFailurePolicy.MayCleanStage(false,false,false,false),"clean pre-prepare stage may be cleaned");
        Check(!ImportFailurePolicy.MayCleanStage(false,true,false,false),"uncertain abandon is not retried");
        Check(!ImportFailurePolicy.MayCleanStage(false,false,true,false),"uncertain media add/track preserves recovery evidence");
        Check(!ImportFailurePolicy.MayCleanStage(false,false,false,true),"uncertain shared reference creation preserves recovery evidence");
        var path=Path.Combine(Path.GetTempPath(),"SMM-stage3-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try {Journals(path);}
        finally {Directory.Delete(path,true);}
        Console.WriteLine("PASS: "+checks+" Stage 3 import safety checks");
    }
}
