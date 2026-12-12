namespace Soundroom;

internal sealed record TrackMetadataEdits(string? Title = null, string? Artist = null, string? Album = null, string? AlbumArtist = null)
{
    public bool IsEmpty => Title is null && Artist is null && Album is null && AlbumArtist is null;
}
internal sealed record OriginalTrackMetadata(string Title, string Artist, string Album, Dictionary<string, string> Tags);
