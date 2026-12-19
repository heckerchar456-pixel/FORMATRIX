namespace OpenUtau.Core.V7;

public sealed class V7AiParams
{
	public float pitchFine { get; set; } = 0.5f;

	public float pitchDriftStart { get; set; } = 0.5f;

	public float pitchDriftEnd { get; set; } = 0.5f;

	public float pitchScalingCenter { get; set; } = 0.5f;

	public float pitchScalingOrigin { get; set; } = 0.5f;

	public float pitchTransitionStart { get; set; } = 0.5f;

	public float pitchTransitionEnd { get; set; } = 0.5f;

	public float amplitudeWhole { get; set; } = 0.5f;

	public float amplitudeStart { get; set; } = 0.5f;

	public float amplitudeEnd { get; set; } = 0.5f;

	public float vibratoLeadingDepth { get; set; } = 0.5f;

	public float vibratoFollowingDepth { get; set; } = 0.5f;
}
