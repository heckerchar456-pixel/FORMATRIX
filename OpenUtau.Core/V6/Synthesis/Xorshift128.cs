namespace OpenUtau.Core.V6.Synthesis;

internal sealed class Xorshift128
{
	private uint x = 2714967881u;

	private uint y = 2238813396u;

	private uint z = 1250077441u;

	private uint w = 3820100336u;

	public uint Next()
	{
		uint num = x ^ (x << 11);
		x = y;
		y = z;
		z = w;
		w = w ^ (w >> 19) ^ num ^ (num >> 8);
		return w;
	}

	public double Gauss(double mean = 0.0, double scale = 1.0)
	{
		double num = 0.0;
		for (int i = 0; i < 12; i++)
		{
			num += (double)Next();
		}
		return (num - 25769803770.0) * scale / 4294967295.0 + mean;
	}
}
