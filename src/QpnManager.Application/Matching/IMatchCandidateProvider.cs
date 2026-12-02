namespace QpnManager.Application.Matching;

/// <summary>
/// Level-2/3 matching ports (metadata, content, AI). Core matching works with <see cref="QpnManager.Domain.Matching.ExactFilenameMatcher"/>
/// only; these ports are optional extensions and must never overwrite a confirmed manual link.
/// </summary>
public interface IMatchCandidateProvider
{
    string Method { get; }

    /// <summary>Returns candidate file paths with a confidence in [0,1]; never auto-confirms a link.</summary>
    Task<IReadOnlyList<MatchCandidate>> FindCandidatesAsync(string qpnCode, CancellationToken ct = default);
}

public sealed record MatchCandidate(string FilePath, double Confidence, string Reason);
