namespace OpenUtau.Core.OpenSv;

/// <summary>
/// LITESV: the OpenSV pipeline for Synthesizer V Lite voicebanks. Lite voices are synthesized by the
/// OPENSV-LITE plugin (see <see cref="OpenSvLiteNative"/>); without the plugin the first render fails
/// with a message asking to install it from Downloadable dependencies.
/// </summary>
public sealed class LiteSvRenderer : OpenSvRenderer
{
	protected override string RendererName => "LITESV";
}
