using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenUtau.Api;
using OpenUtau.Core.G2p;
using OpenUtau.Core.V6.Synthesis;
using OpenUtau.Core.Vocaloid;
using Pinyin;
using WanaKanaNet;

namespace OpenUtau.Core.OpenSv;

public static class OpenSvG2p
{
	private static readonly Dictionary<string, IG2p> Providers = new Dictionary<string, IG2p>();

	private static readonly object Gate = new object();

	private static IG2p Provider(string language)
	{
		lock (Gate)
		{
			if (Providers.TryGetValue(language, out IG2p value))
			{
				return value;
			}
			value = language switch
			{
				"english" => (IG2p)new ArpabetG2p(), 
				"japanese" => new JapaneseMonophoneG2p(), 
				"spanish" => new SpanishG2p(), 
				"korean" => new KoreanG2p(), 
				_ => throw new NotSupportedException("No G2P provider for " + language), 
			};
			return Providers[language] = value;
		}
	}

	public static string[] Query(string lyric, string? hint, string language, OpenSvSinger? singer = null)
	{
		IReadOnlyDictionary<string, OpenSvPhones.Phone> readOnlyDictionary = OpenSvPhones.Get(language);
		string[] array;
		if (!string.IsNullOrWhiteSpace(hint))
		{
			array = hint.Trim().Trim(new char[2] { '[', ']' }).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (language == "english")
			{
				array = array.SelectMany((string phone) =>
				{
					string text3 = Normalize(phone, language);
					return (!readOnlyDictionary.ContainsKey(text3)) ? PhonemeConversion.ToArpabet(phone) : new string[1] { text3 };
				}).ToArray();
			}
		}
		else
		{
			bool flag;
			switch (lyric)
			{
			case "R":
			case "-":
			case "sil":
			case "pau":
			case "SP":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				array = new string[1] { "sil" };
			}
			else
			{
				switch (lyric)
				{
				case "br":
				case "AP":
				case "息":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag)
				{
					array = new string[1] { "br" };
				}
				else
				{
					string[] array2 = Custom(lyric, language, singer);
					if (array2 != null)
					{
						array = array2;
					}
					else
					{
						string text = language;
						if (text == "mandarin" || text == "cantonese")
						{
							array = Chinese(lyric, language);
						}
						else
						{
							lock (Gate)
							{
								array = ((language == "japanese") ? Japanese(lyric) : ((language == "english") ? VocaloidEnglishG2p.QueryEnglishText(lyric) : Provider(language).Query(lyric))) ?? throw new InvalidDataException($"Cannot pronounce '{lyric}' in {language}; enter a phonetic hint");
							}
							array = array.Select((string p) => Normalize(p, language)).ToArray();
						}
					}
				}
			}
		}
		if (array.Length == 0)
		{
			throw new InvalidDataException("Empty pronunciation for '" + lyric + "'");
		}
		string[] array3 = array;
		foreach (string text2 in array3)
		{
			if (!readOnlyDictionary.ContainsKey(text2))
			{
				throw new InvalidDataException($"Phoneme '{text2}' is absent from the {language} OpenSV set. Use a phonetic hint or g2p.json override.");
			}
		}
		return array;
	}

	private static string[]? Custom(string lyric, string language, OpenSvSinger? singer)
	{
		if (singer == null)
		{
			return null;
		}
		string path = Path.Combine(singer.Location, "g2p.json");
		if (!File.Exists(path))
		{
			return null;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
		JsonElement value;
		JsonElement value2;
		return (jsonDocument.RootElement.TryGetProperty(language, out value) && value.TryGetProperty(lyric, out value2)) ? value2.EnumerateArray().Select((JsonElement p) =>
		{
			JsonElement jsonElement = p;
			return jsonElement.GetString();
		}).ToArray() : null;
	}

	private static string Normalize(string phone, string language)
	{
		string result;
		switch (language)
		{
		case "english":
			return Regex.Replace(phone, "[0-9]+$", "").ToLowerInvariant();
		case "japanese":
		{
			if (phone == null)
			{
				goto IL_012a;
			}
			int length = phone.Length;
			if (length != 1)
			{
				if (length != 2)
				{
					goto IL_012a;
				}
				char c = phone[0];
				if (c != 'A')
				{
					if (c != 'S')
					{
						if (c != 'n' || !(phone == "ng"))
						{
							goto IL_012a;
						}
						result = "N";
					}
					else
					{
						if (!(phone == "SP"))
						{
							goto IL_012a;
						}
						result = "sil";
					}
				}
				else
				{
					if (!(phone == "AP"))
					{
						goto IL_012a;
					}
					result = "br";
				}
			}
			else
			{
				char c = phone[0];
				if ((uint)c <= 69u)
				{
					if (c != 'A')
					{
						if (c != 'E')
						{
							goto IL_012a;
						}
						result = "e";
					}
					else
					{
						result = "a";
					}
				}
				else if (c != 'I')
				{
					if (c != 'O')
					{
						if (c != 'U')
						{
							goto IL_012a;
						}
						result = "u";
					}
					else
					{
						result = "o";
					}
				}
				else
				{
					result = "i";
				}
			}
			goto IL_012c;
		}
		case "spanish":
			return phone switch
			{
				"ch" => "ch", 
				"gn" => "J", 
				"G" => "g", 
				"Y" => "ll", 
				"z" => "s", 
				"w" => "U", 
				_ => phone, 
			};
		case "korean":
			if (phone != null)
			{
				int length = phone.Length;
				if (length == 1)
				{
					switch (phone[0])
					{
					case 'a':
						break;
					case 'e':
						goto IL_0377;
					case 'r':
						goto IL_0382;
					case 'M':
						goto IL_0392;
					case 'N':
						goto IL_039a;
					case 'K':
						goto IL_03a2;
					case 'P':
						goto IL_03aa;
					case 'T':
						goto IL_03b2;
					case 'L':
						goto IL_03ba;
					case 'j':
						goto IL_03ca;
					case 'y':
						goto IL_03fa;
					default:
						goto IL_0402;
					}
					result = "6";
					goto IL_0404;
				}
				if (length == 2)
				{
					switch (phone[1])
					{
					case 'o':
						break;
					case 'u':
						goto IL_02ae;
					case 'G':
						goto IL_02c3;
					case 'h':
						goto IL_02d8;
					case 'j':
						goto IL_02ed;
					case 'k':
						goto IL_0302;
					case 'p':
						goto IL_0317;
					case 't':
						goto IL_032c;
					case 's':
						goto IL_0341;
					default:
						goto IL_0402;
					}
					if (phone == "eo")
					{
						result = "V";
						goto IL_0404;
					}
				}
			}
			goto IL_0402;
		default:
			{
				return phone;
			}
			IL_03b2:
			result = "t";
			goto IL_0404;
			IL_03aa:
			result = "p";
			goto IL_0404;
			IL_039a:
			result = "n";
			goto IL_0404;
			IL_0341:
			if (!(phone == "ss"))
			{
				goto IL_0402;
			}
			result = "s_t";
			goto IL_0404;
			IL_0377:
			result = "e_o";
			goto IL_0404;
			IL_032c:
			if (!(phone == "tt"))
			{
				goto IL_0402;
			}
			result = "t_t";
			goto IL_0404;
			IL_012c:
			return result;
			IL_0317:
			if (!(phone == "pp"))
			{
				goto IL_0402;
			}
			result = "p_t";
			goto IL_0404;
			IL_0402:
			result = phone;
			goto IL_0404;
			IL_0302:
			if (!(phone == "kk"))
			{
				goto IL_0402;
			}
			result = "k_t";
			goto IL_0404;
			IL_0404:
			return result;
			IL_02ed:
			if (!(phone == "jj"))
			{
				goto IL_0402;
			}
			result = "ts\\_h";
			goto IL_0404;
			IL_02d8:
			if (!(phone == "ch"))
			{
				goto IL_0402;
			}
			result = "ts\\h";
			goto IL_0404;
			IL_012a:
			result = phone;
			goto IL_012c;
			IL_02c3:
			if (!(phone == "NG"))
			{
				goto IL_0402;
			}
			result = "N";
			goto IL_0404;
			IL_02ae:
			if (!(phone == "eu"))
			{
				goto IL_0402;
			}
			result = "M";
			goto IL_0404;
			IL_0392:
			result = "m";
			goto IL_0404;
			IL_0382:
			result = "4";
			goto IL_0404;
			IL_03a2:
			result = "k";
			goto IL_0404;
			IL_03fa:
			result = "j";
			goto IL_0404;
			IL_03ca:
			result = "dz\\";
			goto IL_0404;
			IL_03ba:
			result = "l";
			goto IL_0404;
		}
	}

	private static string[]? Japanese(string lyric)
	{
		if (Regex.IsMatch(lyric, "^[A-Za-z']+$"))
		{
			lyric = WanaKana.ToHiragana(lyric.ToLowerInvariant(), (WanaKanaOptions)null);
		}
		IG2p iG2p = Provider("japanese");
		string[] array = iG2p.Query(lyric);
		if (array != null)
		{
			return array;
		}
		if (Regex.IsMatch(lyric, "^[A-Za-z']+$"))
		{
			lyric = WanaKana.ToHiragana(lyric.ToLowerInvariant(), (WanaKanaOptions)null);
		}
		List<string> list = new List<string>();
		int num = 0;
		while (num < lyric.Length)
		{
			bool flag = lyric[num] == 'ー';
			if (flag)
			{
				bool flag2;
				switch (list.LastOrDefault())
				{
				case "a":
				case "i":
				case "u":
				case "e":
				case "o":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			if (flag)
			{
				list.Add(list[list.Count - 1]);
				num++;
				continue;
			}
			bool flag3 = false;
			for (int num2 = Math.Min(4, lyric.Length - num); num2 > 0; num2--)
			{
				string[] array2 = iG2p.Query(lyric.Substring(num, num2));
				if (array2 != null && array2.Length != 0)
				{
					list.AddRange(array2);
					num += num2;
					flag3 = true;
					break;
				}
			}
			if (flag3)
			{
				continue;
			}
			return null;
		}
		return list.ToArray();
	}

	private static string[] Chinese(string lyric, string language)
	{
		return lyric.Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany((string word) => word.All((char character) => ((ChineseG2p)Pinyin.Instance).IsHanzi(character.ToString())) ? word.Select((char character) => character.ToString()) : new string[1] { word }).SelectMany((string syllable) => ChineseSyllable(syllable, language))
			.ToArray();
	}

	private static string[] ChineseSyllable(string lyric, string language)
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		object obj;
		if (!(language == "mandarin"))
		{
			Jyutping instance = Jyutping.Instance;
			int num = 1;
			List<string> list = new List<string>(num);
			CollectionsMarshal.SetCount(list, num);
			CollectionsMarshal.AsSpan(list)[0] = lyric;
			obj = ((IEnumerable<PinyinRes>)instance.HanziToPinyin(list, (Style)0, (Error)0, true)).First().pinyin;
		}
		else
		{
			obj = BaseChinesePhonemizer.Romanize(new string[1] { lyric })[0];
		}
		string text = (string)obj;
		string text2 = Regex.Replace(text.ToLowerInvariant().Replace("ü", "v").Replace("u:", "v"), "[1-6]$", "");
		Dictionary<string, string> dictionary = ((language == "mandarin") ? ParseMap("zh=ts` ch=ts`h sh=s` b=p p=ph m=m f=f d=t t=th n=n l=l g=k k=kh h=x j=ts\\ q=ts\\h x=s\\ r=z` z=ts c=tsh s=s") : ParseMap("gw=kw kw=kwh ng=N b=p p=ph m=m f=f d=t t=th n=n l=l g=k k=kh h=h z=ts c=tsh s=s j=j w=w"));
		bool flag = language == "cantonese";
		if (flag)
		{
			flag = ((text2 == "m" || text2 == "ng") ? true : false);
		}
		string text3 = (flag ? "" : (dictionary.Keys.OrderByDescending((string k) => k.Length).FirstOrDefault(text2.StartsWith) ?? ""));
		string text4 = text2.Substring(text3.Length);
		if (language == "mandarin")
		{
			switch (text3)
			{
			case "j":
			case "q":
			case "x":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag && text4.StartsWith('u'))
			{
				text4 = "v" + text4.Substring(1);
			}
			if (text2.StartsWith('y'))
			{
				text4 = text2 switch
				{
					"yi" => "i", 
					"yin" => "in", 
					"ying" => "ing", 
					"yu" => "v", 
					"yue" => "ve", 
					"yuan" => "van", 
					"yun" => "vn", 
					_ => "i" + text2.Substring(1), 
				};
			}
			if (text2.StartsWith('w'))
			{
				text4 = ((text2 == "wu") ? "u" : ("u" + text2.Substring(1)));
			}
			flag = text4 == "i";
			if (flag)
			{
				bool flag2;
				switch (text3)
				{
				case "zh":
				case "ch":
				case "sh":
				case "r":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			if (flag)
			{
				text4 = "retro";
			}
			else
			{
				flag = text4 == "i";
				if (flag)
				{
					bool flag3;
					switch (text3)
					{
					case "z":
					case "c":
					case "s":
						flag3 = true;
						break;
					default:
						flag3 = false;
						break;
					}
					flag = flag3;
				}
				if (flag)
				{
					text4 = "dental";
				}
			}
		}
		if (!((language == "mandarin") ? ParseMap("a=a o=o e=7 i=i u=u v=y ai=a,:\\i ei=e,:\\i ao=AU ou=@U an=a,:n en=@,:n ang=A,N eng=@,N ong=U,N ia=ia ie=ie iao=iAU iou=iU iu=iU ian=iE,:n in=i,:n iang=iA,N ing=i,N iong=y,N ua=u,a uo=uo uai=u,a,:\\i uei=u,e,:\\i ui=u,e,:\\i uan=u,a,:n uen=u,@,:n un=u,@,:n uang=u,A,N ueng=u,@,N ve=y{ van=y{,:n vn=y,:n er=r\\` retro=i` dental=i\\") : ParseMap("aa=a a=6 e=E i=i o=O u=u oe=9 eo=8 yu=y aai=a,:i aau=a,:u aat=a,:t_} aap=a,:p_} aak=a,:k_} aan=a,:n aam=a,:m aang=a,:N ai=6,:i au=6,:u an=6,:n am=6,:m ang=6,:N at=6,:t_} ap=6,:p_} ak=6,:k_} ei=e,:i eu=E,:u eng=E,:N ek=E,:k_} iu=i,:u in=i,:n im=i,:m ing=I,:N it=i,:t_} ip=i,:p_} ik=I,:k_} oi=O,:i ou=o,:u on=O,:n ong=O,:N ot=O,:t_} ok=O,:k_} ui=u,:i un=u,:n ung=U,:N ut=u,:t_} uk=U,:k_} oeng=9,:N oek=9,:k_} eoi=8,:i eon=8,:n eot=8,:t_} yun=y,:n yut=y,:t_} m=m= ng=N=")).TryGetValue(text4, out string value))
		{
			throw new InvalidDataException($"Unknown {language} syllable '{text}'; enter XSAMPA phonemes");
		}
		return ((text3.Length > 0) ? dictionary[text3].Split(',') : Array.Empty<string>()).Concat(value.Split(',')).ToArray();
	}

	private static Dictionary<string, string> ParseMap(string text)
	{
		return text.Split(' ').ToDictionary((string entry) => entry.Substring(0, entry.IndexOf('=')), (string entry) => entry.Substring(entry.IndexOf('=') + 1));
	}
}
