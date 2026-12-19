using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace OpenUtau.Core;

internal static class StdCreatorImage
{
	internal record Note(string lyric, double start, double duration, float pitch, string? phonemes, int language = 0, bool manual = true);

	private const string SupportedHash = "B568E9A30021F46E08F8564F97B8CDF0E2F84673BFE4FAD129D6F53B93C881C5";

	private const int CodeRva = 11386880;

	private const int DataRva = 11390976;

	private const int MainRva = 265808;

	private const int PreviewRva = 1223040;

	private const int WaveCompleteRva = 1224484;

	private const int ExitProcessIatRva = 11321328;

	private const int SuccessOffset = 256;

	private const int NotesOffset = 256;

	private const int TextOffset = 12288;

	public static void Write(string engine, string destination, string bank, string resources, string wav, Note[] notes)
	{
		byte[] array = File.ReadAllBytes(engine);
		if (Convert.ToHexString(SHA256.HashData(array)) != "B568E9A30021F46E08F8564F97B8CDF0E2F84673BFE4FAD129D6F53B93C881C5")
		{
			throw new InvalidDataException("This SynthV STD backend needs the supported Windows x64 Creator 2 build.");
		}
		byte[] data = new byte[65536];
		MemoryStream buffer = new MemoryStream(data);
		BinaryWriter payload;
		int cursor;
		MemoryStream code;
		BinaryWriter asm;
		MemoryStream output;
		BinaryWriter peWriter;
		try
		{
			payload = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true);
			try
			{
				cursor = 12288;
				(int, int) tuple = AddString(bank);
				(int, int) tuple2 = AddString(resources);
				(int, int) tuple3 = AddString(wav);
				for (int i = 0; i < notes.Length; i++)
				{
					Note note = notes[i];
					(int, int) tuple4 = AddString(note.lyric);
					buffer.Position = 256 + i * 48;
					payload.Write((long)tuple4.Item2);
					payload.Write((long)(tuple4.Item1 - 11390976));
					payload.Write((long)tuple4.Item2);
					payload.Write(note.start);
					payload.Write(note.pitch);
					payload.Write(0);
					payload.Write(note.duration);
				}
				code = new MemoryStream();
				try
				{
					asm = new BinaryWriter(code, Encoding.UTF8, leaveOpen: true);
					try
					{
						asm.Write(new byte[4] { 72, 131, 236, 88 });
						Lea(72, 5, 11390976);
						Lea(72, 13, 11391232);
						asm.Write((byte)186);
						asm.Write(notes.Length);
						asm.Write(new byte[12]
						{
							72, 1, 65, 8, 72, 131, 193, 48, 255, 202,
							117, 244
						});
						Lea(72, 13, 11390976);
						Lea(72, 21, tuple.Item1);
						asm.Write(new byte[2] { 65, 184 });
						asm.Write(tuple.Item2);
						Lea(76, 13, tuple2.Item1);
						StackImmediate(32, tuple2.Item2);
						StackAddress(40, 11391232);
						StackImmediate(48, notes.Length);
						StackAddress(56, tuple3.Item1);
						StackImmediate(64, tuple3.Item2);
						asm.Write((byte)232);
						RipRelative(1223040);
						Exit(1);
						code.Position = 256L;
						Exit(0);
						int num = BitConverter.ToInt32(array, 60);
						int num2 = num + 24;
						int num3 = num2 + BitConverter.ToUInt16(array, num + 20);
						int num4 = BitConverter.ToUInt16(array, num + 6);
						int num5 = num3 + num4 * 40;
						if (num5 + 80 > BitConverter.ToInt32(array, num2 + 60))
						{
							throw new InvalidDataException("Creator image has no room for the preview sections.");
						}
						int num6 = Align(array.Length, 512);
						int num7 = num6 + 512;
						int num8 = Align(cursor, 512);
						Array.Resize(ref array, num7 + num8);
						output = new MemoryStream(array);
						try
						{
							peWriter = new BinaryWriter(output);
							try
							{
								output.Position = num + 6;
								peWriter.Write((ushort)(num4 + 2));
								Put(num2 + 56, Align(11390976 + cursor, 4096));
								Put(num2 + 64, 0);
								Section(num5, ".oustxt", (int)code.Length, 11386880, num6, 1610612768u);
								Section(num5 + 40, ".ousdat", cursor, 11390976, num7, 3221225536u);
								Jump(265808, 11386880);
								Jump(1224484, 11387136);
								output.Position = num6;
								peWriter.Write(code.ToArray());
								output.Position = num7;
								peWriter.Write(data, 0, cursor);
								File.WriteAllBytes(destination, array);
							}
							finally
							{
								if (peWriter != null)
								{
									((IDisposable)peWriter).Dispose();
								}
							}
						}
						finally
						{
							if (output != null)
							{
								((IDisposable)output).Dispose();
							}
						}
					}
					finally
					{
						if (asm != null)
						{
							((IDisposable)asm).Dispose();
						}
					}
				}
				finally
				{
					if (code != null)
					{
						((IDisposable)code).Dispose();
					}
				}
			}
			finally
			{
				if (payload != null)
				{
					((IDisposable)payload).Dispose();
				}
			}
		}
		finally
		{
			if (buffer != null)
			{
				((IDisposable)buffer).Dispose();
			}
		}
		(int address, int length) AddString(string value)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(value);
			if (bytes.Length >= data.Length - cursor)
			{
				throw new InvalidDataException("STD phrase text is too large.");
			}
			buffer.Position = cursor;
			payload.Write(bytes);
			int item = 11390976 + cursor;
			cursor += bytes.Length + 1;
			return (address: item, length: bytes.Length);
		}
		static int Align(int value, int alignment)
		{
			return (value + alignment - 1) & -alignment;
		}
		void Exit(int status)
		{
			asm.Write((byte)185);
			asm.Write(status);
			asm.Write(new byte[2] { 255, 21 });
			RipRelative(11321328);
			asm.Write(new byte[2] { 15, 11 });
		}
		void Jump(int from, int to)
		{
			output.Position = 1024 + from - 4096;
			peWriter.Write((byte)233);
			peWriter.Write(to - from - 5);
		}
		void Lea(byte rex, byte modRm, int target)
		{
			asm.Write(new byte[3] { rex, 141, modRm });
			RipRelative(target);
		}
		void Put(int offset, int value)
		{
			output.Position = offset;
			peWriter.Write(value);
		}
		void RipRelative(int target)
		{
			asm.Write(target - (11386880 + (int)code.Position + 4));
		}
		void Section(int offset, string name, int size, int rva, int fileOffset, uint flags)
		{
			output.Position = offset;
			peWriter.Write(Encoding.ASCII.GetBytes(name.PadRight(8, '\0')));
			peWriter.Write(size);
			peWriter.Write(rva);
			peWriter.Write(Align(size, 512));
			peWriter.Write(fileOffset);
			output.Position = offset + 36;
			peWriter.Write(flags);
		}
		void StackAddress(byte offset, int address)
		{
			Lea(72, 5, address);
			asm.Write(new byte[5] { 72, 137, 68, 36, offset });
		}
		void StackImmediate(byte offset, int value)
		{
			asm.Write(new byte[5] { 72, 199, 68, 36, offset });
			asm.Write(value);
		}
	}
}
