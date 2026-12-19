using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenUtau.Core.V6.Synthesis;
using OpenUtau.Core.Vocaloid;

namespace OpenUtau.Core.V6;

public static class V6G2p
{
	private sealed class EnglishDictionary
	{
		private static readonly HashSet<string> Phonemes = new HashSet<string>(EnglishVowels.Concat("b bh d dh D dZ f g gh h j k kh l l0 m n N p ph r s S t th T tS v w z Z".Split(' ')));

		private static readonly Dictionary<string, EnglishDictionary> loaded = new Dictionary<string, EnglishDictionary>();

		private readonly Dictionary<string, string> plain = new Dictionary<string, string>();

		private readonly Dictionary<string, string> hyphenated = new Dictionary<string, string>();

		public static EnglishDictionary Load(string nativeDirectory)
		{
			string fullPath = Path.GetFullPath(Path.Combine(nativeDirectory, "G2PAManager_ENG.dll"));
			lock (loaded)
			{
				if (!loaded.TryGetValue(fullPath, out EnglishDictionary value))
				{
					return loaded[fullPath] = new EnglishDictionary(fullPath);
				}
				return value;
			}
		}

		public string? Find(string word)
		{
			if (!(word.Contains('-') ? hyphenated : plain).TryGetValue(word, out string value))
			{
				return null;
			}
			return value;
		}

		private EnglishDictionary(string path)
		{
			byte[] dll = File.ReadAllBytes(path);
			int num = BitConverter.ToInt32(dll, 60);
			int num2 = num + 24;
			ulong imageBase = BitConverter.ToUInt64(dll, num2 + 24);
			int sectionTable = num2 + BitConverter.ToUInt16(dll, num + 20);
			Dictionary<string, (uint, uint, uint)> dictionary = (from i in Enumerable.Range(0, BitConverter.ToUInt16(dll, num + 6))
				select sectionTable + 40 * i).ToDictionary((int header) => Encoding.ASCII.GetString(dll, header, 8).TrimEnd('\0'), (int header) => (address: BitConverter.ToUInt32(dll, header + 12), size: BitConverter.ToUInt32(dll, header + 16), offset: BitConverter.ToUInt32(dll, header + 20)));
			(uint address, uint size, uint offset) rdata = dictionary[".rdata"];
			(uint, uint, uint) tuple = dictionary[".data"];
			for (long num3 = tuple.Item3; num3 + 16 <= tuple.Item3 + tuple.Item2; num3 += 16)
			{
				string text = Text(BitConverter.ToUInt64(dll, (int)num3));
				string text2 = Text(BitConverter.ToUInt64(dll, (int)num3 + 8));
				if (!string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(text2) && text.All((char c) =>
				{
					switch (c)
					{
					case '\'':
					case '-':
					case '0':
					case '1':
					case '2':
					case '3':
					case '4':
					case '5':
					case '6':
					case '7':
					case '8':
					case '9':
					case 'A':
					case 'B':
					case 'C':
					case 'D':
					case 'E':
					case 'F':
					case 'G':
					case 'H':
					case 'I':
					case 'J':
					case 'K':
					case 'L':
					case 'M':
					case 'N':
					case 'O':
					case 'P':
					case 'Q':
					case 'R':
					case 'S':
					case 'T':
					case 'U':
					case 'V':
					case 'W':
					case 'X':
					case 'Y':
					case 'Z':
						return true;
					default:
						return false;
					}
				}) && text2.Split(' ').All(Phonemes.Contains))
				{
					string text3 = text.ToLowerInvariant();
					plain.TryAdd(text3.Replace("-", ""), text2);
					hyphenated.TryAdd(text3, text2);
				}
				string? Text(ulong pointer)
				{
					ulong num4 = pointer - imageBase - rdata.address;
					if (pointer < imageBase + rdata.address || num4 >= rdata.size)
					{
						return null;
					}
					int num5 = (int)(rdata.offset + num4);
					int i;
					for (i = num5; i + 1 < dll.Length && (dll[i] | dll[i + 1]) != 0; i += 2)
					{
					}
					return Encoding.Unicode.GetString(dll, num5, i - num5);
				}
			}
			if (plain.Count == 0)
			{
				throw new InvalidDataException(path + " holds no VOCALOID6 English dictionary.");
			}
		}
	}

	private static readonly HashSet<string> JapaneseVowels = new HashSet<string> { "a", "i", "M", "e", "o" };

	private static readonly HashSet<string> EnglishVowels = new HashSet<string>("{ @ @r @U aI aU e eI I i: O: OI Q U u: V I@ O@ Q@ U@ e@ A: 3: oU aa ae ah ao aw ay eh er ey ih iy ow oy uh uw".Split(' '));

	private static readonly HashSet<string> ChineseVowels = new HashSet<string>("7 @N @U @_n @` AN AU UN aI a_n ei iN i_n i` y_n y a i u o ia i@U iAN iAU iE_n iE_r iUN u@N u@_n uAN ua uaI ua_n uei uo yE_r y{_n".Split(' '));

	private static readonly Dictionary<string, string> Kana = Table("ぁ=a|あ=a|ぃ=i|い=i|ぅ=M|う=M|ぇ=e|え=e|ぉ=o|お=o|か=k a|が=g a|き=k' i|ぎ=g' i|く=k M|ぐ=g M|け=k e|げ=g e|こ=k o|ご=g o|さ=s a|ざ=dz a|し=S i|じ=dZ i|す=s M|ず=dz M|せ=s e|ぜ=dz e|そ=s o|ぞ=dz o|た=t a|だ=d a|ち=tS i|ぢ=dZ i|っ=Sil|つ=ts M|づ=dz M|て=t e|で=d e|と=t o|ど=d o|な=n a|に=J i|ぬ=n M|ね=n e|の=n o|は=h a|ば=b a|ぱ=p a|ひ=C i|び=b' i|ぴ=p' i|ふ=p\\ M|ぶ=b M|ぷ=p M|へ=h e|べ=b e|ぺ=p e|ほ=h o|ぼ=b o|ぽ=p o|ま=m a|み=m' i|む=m M|め=m e|も=m o|ゃ=j a|や=j a|ゅ=j M|ゆ=j M|ょ=j o|よ=j o|ら=4 a|り=4' i|る=4 M|れ=4 e|ろ=4 o|ゎ=w a|わ=w a|ゐ=w i|ゑ=w e|を=o|ん=N\\|ヴ=b M|ヵ=k a|ヶ=k e|ー=-");

	private static readonly Dictionary<string, string> KanaPairs = Table("ぃぇ=j e|いぇ=j e|ぅぃ=w i|ぅぇ=w e|ぅぉ=w o|うぃ=w i|うぇ=w e|うぉ=w o|きぇ=k' e|きゃ=k' a|きゅ=k' M|きょ=k' o|ぎぇ=g' e|ぎゃ=g' a|ぎゅ=g' M|ぎょ=g' o|しぇ=S e|しゃ=S a|しゅ=S M|しょ=S o|じぇ=dZ e|じゃ=dZ a|じゅ=dZ M|じょ=dZ o|すぃ=s i|ずぃ=dz i|ちぇ=tS e|ちゃ=tS a|ちゅ=tS M|ちょ=tS o|つぁ=ts a|つぃ=ts i|つぇ=ts e|つぉ=ts o|てぃ=t' i|てぇ=t' e|てゃ=t' a|てゅ=t' M|てょ=t' o|でぃ=d' i|でぇ=d' e|でゃ=d' a|でゅ=d' M|でょ=d' o|とぅ=t M|どぅ=d M|にぇ=J e|にゃ=J a|にゅ=J M|にょ=J o|ひぇ=C e|ひゃ=C a|ひゅ=C M|ひょ=C o|びぇ=b' e|びゃ=b' a|びゅ=b' M|びょ=b' o|ぴぇ=p' e|ぴゃ=p' a|ぴゅ=p' M|ぴょ=p' o|ふぁ=p\\ a|ふぃ=p\\' i|ふぇ=p\\ e|ふぉ=p\\ o|ふゃ=p\\' a|ふゅ=p\\' M|みぇ=m' e|みゃ=m' a|みゅ=m' M|みょ=m' o|りぇ=4' e|りゃ=4' a|りゅ=4' M|りょ=4' o");

	private static readonly Dictionary<string, string> Romaji = Table("a=a|e=e|i=i|m=N\\|n=N\\|o=o|u=M|ba=b a|be=b e|bi=b' i|bo=b o|bu=b M|da=d a|de=d e|di=d' i|do=d o|du=d M|fa=p\\ a|fe=p\\ e|fi=p\\' i|fo=p\\ o|fu=p\\ M|ga=g a|ge=g e|gi=g' i|go=g o|gu=g M|ha=h a|he=h e|hi=C i|ho=h o|ja=dZ a|je=dZ e|ji=dZ i|jo=dZ o|ju=dZ M|ka=k a|ke=k e|ki=k' i|ko=k o|ku=k M|ma=m a|me=m e|mi=m' i|mo=m o|mu=m M|na=n a|ne=n e|ni=J i|nn=N\\|no=n o|nu=n M|pa=p a|pe=p e|pi=p' i|po=p o|pu=p M|ra=4 a|re=4 e|ri=4' i|ro=4 o|ru=4 M|sa=s a|se=s e|si=s i|so=s o|su=s M|ta=t a|te=t e|ti=t' i|to=t o|tu=t M|wa=w a|we=w e|wi=w i|wo=w o|ya=j a|ye=j e|yo=j o|yu=j M|za=dz a|ze=dz e|zi=dz i|zo=dz o|zu=dz M|bya=b' a|bye=b' e|byo=b' o|byu=b' M|cha=tS a|che=tS e|chi=tS i|cho=tS o|chu=tS M|dya=d' a|dye=d' e|dyo=d' o|dyu=d' M|fya=p\\' a|fyu=p\\' M|gya=g' a|gye=g' e|gyo=g' o|gyu=g' M|hya=C a|hye=C e|hyo=C o|hyu=C M|kya=k' a|kye=k' e|kyo=k' o|kyu=k' M|ltu=Sil|mya=m' a|mye=m' e|myo=m' o|myu=m' M|nya=J a|nye=J e|nyo=J o|nyu=J M|pya=p' a|pye=p' e|pyo=p' o|pyu=p' M|rya=4' a|rye=4' e|ryo=4' o|ryu=4' M|sha=S a|she=S e|shi=S i|sho=S o|shu=S M|tsa=ts a|tse=ts e|tsi=ts i|tso=ts o|tsu=ts M|tya=t' a|tye=t' e|tyo=t' o|tyu=t' M|xtu=Sil|ltsu=Sil|xtsu=Sil");

	private static readonly Dictionary<string, string> Chinese = Table("a=a|ai=aI|an=a_n|ang=AN|ao=AU|ba=p a|bai=p aI|ban=p a_n|bang=p AN|bao=p AU|bei=p ei|ben=p @_n|beng=p @N|bi=p i|bian=p iE_n|biao=p iAU|bie=p iE_r|bin=p i_n|bing=p iN|bo=p o|bu=p u|ca=ts_h a|cai=ts_h aI|can=ts_h a_n|cang=ts_h AN|cao=ts_h AU|ce=ts_h 7|cen=ts_h @_n|ceng=ts_h @N|cha=ts`_h a|chai=ts`_h aI|chan=ts`_h a_n|chang=ts`_h AN|chao=ts`_h AU|che=ts`_h 7|chen=ts`_h @_n|cheng=ts`_h @N|chi=ts`_h i`|chong=ts`_h UN|chou=ts`_h @U|chu=ts`_h u|chua=ts`_h ua|chuai=ts`_h uaI|chuan=ts`_h ua_n|chuang=ts`_h uAN|chui=ts`_h uei|chun=ts`_h u@_n|chuo=ts`_h uo|ci=ts_h i\\|cong=ts_h UN|cou=ts_h @U|cu=ts_h u|cuan=ts_h ua_n|cui=ts_h uei|cun=ts_h u@_n|cuo=ts_h uo|da=t a|dai=t aI|dan=t a_n|dang=t AN|dao=t AU|de=t 7|dei=t ei|den=t @_n|deng=t @N|di=t i|dia=t ia|dian=t iE_n|diao=t iAU|die=t iE_r|ding=t iN|diu=t i@U|dong=t UN|dou=t @U|du=t u|duan=t ua_n|dui=t uei|dun=t u@_n|duo=t uo|e=7|ei=ei|en=@_n|er=@`|fa=f a|fan=f a_n|fang=f AN|fei=f ei|fen=f @_n|feng=f @N|fo=f o|fou=f @U|fu=f u|ga=k a|gai=k aI|gan=k a_n|gang=k AN|gao=k AU|ge=k 7|gei=k ei|gen=k @_n|geng=k @N|gong=k UN|gou=k @U|gu=k u|gua=k ua|guai=k uaI|guan=k ua_n|guang=k uAN|gui=k uei|gun=k u@_n|guo=k uo|ha=x a|hai=x aI|han=x a_n|hang=x AN|hao=x AU|he=x 7|hei=x ei|hen=x @_n|heng=x @N|hong=x UN|hou=x @U|hu=x u|hua=x ua|huai=x uaI|huan=x ua_n|huang=x uAN|hui=x uei|hun=x u@_n|huo=x uo|i=i|ia=ia|ian=iE_n|iang=iAN|iao=iAU|ie=iE_r|in=i_n|ing=iN|iong=iUN|iou=i@U|iu=i@U|ji=ts\\ i|jia=ts\\ ia|jian=ts\\ iE_n|jiang=ts\\ iAN|jiao=ts\\ iAU|jie=ts\\ iE_r|jin=ts\\ i_n|jing=ts\\ iN|jiong=ts\\ iUN|jiu=ts\\ i@U|ju=ts\\ y|juan=ts\\ y{_n|jue=ts\\ yE_r|jun=ts\\ y_n|ka=k_h a|kai=k_h aI|kan=k_h a_n|kang=k_h AN|kao=k_h AU|ke=k_h 7|kei=k_h ei|ken=k_h @_n|keng=k_h @N|kong=k_h UN|kou=k_h @U|ku=k_h u|kua=k_h ua|kuai=k_h uaI|kuan=k_h ua_n|kuang=k_h uAN|kui=k_h uei|kun=k_h u@_n|kuo=k_h uo|la=l a|lai=l aI|lan=l a_n|lang=l AN|lao=l AU|le=l 7|lei=l ei|leng=l @N|li=l i|lia=l ia|lian=l iE_n|liang=l iAN|liao=l iAU|lie=l iE_r|lin=l i_n|ling=l iN|liu=l i@U|lo=l o|long=l UN|lou=l @U|lu=l u|luan=l ua_n|lun=l u@_n|luo=l uo|lv=l y|lve=l yE_r|ma=m a|mai=m aI|man=m a_n|mang=m AN|mao=m AU|me=m 7|mei=m ei|men=m @_n|meng=m @N|mi=m i|mian=m iE_n|miao=m iAU|mie=m iE_r|min=m i_n|ming=m iN|miu=m i@U|mo=m o|mou=m @U|mu=m u|na=n a|nai=n aI|nan=n a_n|nang=n AN|nao=n AU|ne=n 7|nei=n ei|nen=n @_n|neng=n @N|ni=n i|nian=n iE_n|niang=n iAN|niao=n iAU|nie=n iE_r|nin=n i_n|ning=n iN|niu=n i@U|nong=n UN|nou=n @U|nu=n u|nuan=n ua_n|nuo=n uo|nv=n y|nve=n yE_r|o=o|ou=@U|pa=p_h a|pai=p_h aI|pan=p_h a_n|pang=p_h AN|pao=p_h AU|pei=p_h ei|pen=p_h @_n|peng=p_h @N|pi=p_h i|pian=p_h iE_n|piao=p_h iAU|pie=p_h iE_r|pin=p_h i_n|ping=p_h iN|po=p_h o|pou=p_h @U|pu=p_h u|qi=ts\\_h i|qia=ts\\_h ia|qian=ts\\_h iE_n|qiang=ts\\_h iAN|qiao=ts\\_h iAU|qie=ts\\_h iE_r|qin=ts\\_h i_n|qing=ts\\_h iN|qiong=ts\\_h iUN|qiu=ts\\_h i@U|qu=ts\\_h y|quan=ts\\_h y{_n|que=ts\\_h yE_r|qun=ts\\_h y_n|ran=z` a_n|rang=z` AN|rao=z` AU|re=z` 7|ren=z` @_n|reng=z` @N|ri=z` i`|rong=z` UN|rou=z` @U|ru=z` u|ruan=z` ua_n|rui=z` uei|run=z` u@_n|ruo=z` uo|sa=s a|sai=s aI|san=s a_n|sang=s AN|sao=s AU|se=s 7|sen=s @_n|seng=s @N|sha=s` a|shai=s` aI|shan=s` a_n|shang=s` AN|shao=s` AU|she=s` 7|shei=s` ei|shen=s` @_n|sheng=s` @N|shi=s` i`|shou=s` @U|shu=s` u|shua=s` ua|shuai=s` uaI|shuan=s` ua_n|shuang=s` uAN|shui=s` uei|shun=s` u@_n|shuo=s` uo|si=s i\\|song=s UN|sou=s @U|su=s u|suan=s ua_n|sui=s uei|sun=s u@_n|suo=s uo|ta=t_h a|tai=t_h aI|tan=t_h a_n|tang=t_h AN|tao=t_h AU|te=t_h 7|teng=t_h @N|ti=t_h i|tian=t_h iE_n|tiao=t_h iAU|tie=t_h iE_r|ting=t_h iN|tong=t_h UN|tou=t_h @U|tu=t_h u|tuan=t_h ua_n|tui=t_h uei|tun=t_h u@_n|tuo=t_h uo|u=u|ua=ua|uai=uaI|uan=ua_n|uang=uAN|uei=uei|uen=u@_n|ueng=u@N|ui=uei|un=u@_n|uo=uo|v=y|van=y{_n|ve=yE_r|vn=y_n|wa=ua|wai=uaI|wan=ua_n|wang=uAN|wei=uei|wen=u@_n|weng=u@N|wo=uo|wu=u|xi=s\\ i|xia=s\\ ia|xian=s\\ iE_n|xiang=s\\ iAN|xiao=s\\ iAU|xie=s\\ iE_r|xin=s\\ i_n|xing=s\\ iN|xiong=s\\ iUN|xiu=s\\ i@U|xu=s\\ y|xuan=s\\ y{_n|xue=s\\ yE_r|xun=s\\ y_n|ya=ia|yan=iE_n|yang=iAN|yao=iAU|ye=iE_r|yi=i|yin=i_n|ying=iN|yong=iUN|you=i@U|yu=y|yuan=y{_n|yue=yE_r|yun=y_n|za=ts a|zai=ts aI|zan=ts a_n|zang=ts AN|zao=ts AU|ze=ts 7|zei=ts ei|zen=ts @_n|zeng=ts @N|zha=ts` a|zhai=ts` aI|zhan=ts` a_n|zhang=ts` AN|zhao=ts` AU|zhe=ts` 7|zhei=ts` ei|zhen=ts` @_n|zheng=ts` @N|zhi=ts` i`|zhong=ts` UN|zhou=ts` @U|zhu=ts` u|zhua=ts` ua|zhuai=ts` uaI|zhuan=ts` ua_n|zhuang=ts` uAN|zhui=ts` uei|zhun=ts` u@_n|zhuo=ts` uo|zi=ts i\\|zong=ts UN|zou=ts @U|zu=ts u|zuan=ts ua_n|zui=ts uei|zun=ts u@_n|zuo=ts uo");

	private static Dictionary<string, string> Table(string table)
	{
		return (from entry in table.Split('|')
			select entry.Split('=')).ToDictionary((string[] entry) => entry[0], (string[] entry) => entry[1]);
	}

	private static bool IsVowel(int language, string phoneme)
	{
		return (language switch
		{
			0 => JapaneseVowels, 
			1 => EnglishVowels, 
			_ => ChineseVowels, 
		}).Contains(phoneme);
	}

	public static string[] Assign(string lyric, string? hint, int language, bool[] extend, string nativeDirectory)
	{
		if (language == 1)
		{
			return AssignEnglish((string.IsNullOrWhiteSpace(hint) ? Syllables(lyric, language, nativeDirectory) : SplitEnglish(hint).ToArray()) ?? throw new InvalidDataException("V6 cannot phonemize '" + lyric + "' in English."), extend);
		}
		string[] array = Enumerable.Repeat("-", extend.Length).ToArray();
		if (!string.IsNullOrWhiteSpace(hint))
		{
			List<string> list = VocaloidEnglishG2p.SplitTokensIntoSyllables(hint.Split(' ', StringSplitOptions.RemoveEmptyEntries), language == 1);
			if (list.Count > 1 && extend.Length > 1)
			{
				int num = Math.Min(list.Count, extend.Length);
				for (int i = 0; i < num; i++)
				{
					if (i == extend.Length - 1 && list.Count > extend.Length)
					{
						array[i] = string.Join(" ", list.Skip(i));
					}
					else
					{
						array[i] = list[i];
					}
				}
				if (extend.Length > list.Count)
				{
					MoveCoda(array, list.Count - 1, extend.Length - 1, language);
				}
				return array;
			}
			array[0] = hint;
			return array;
		}
		string[] array2 = Syllables(lyric, language, nativeDirectory) ?? throw new InvalidDataException($"V6 cannot phonemize '{lyric}' in language {language}.");
		if (array2.Length > 1 && extend.Length > 1)
		{
			int num2 = Math.Min(array2.Length, extend.Length);
			for (int j = 0; j < num2; j++)
			{
				if (j == extend.Length - 1 && array2.Length > extend.Length)
				{
					array[j] = string.Join(" ", array2.Skip(j));
				}
				else
				{
					array[j] = array2[j];
				}
			}
			if (extend.Length > array2.Length)
			{
				MoveCoda(array, array2.Length - 1, extend.Length - 1, language);
			}
			return array;
		}
		if (array2.Length == 1 && extend.Length > 1)
		{
			array[0] = array2[0];
			MoveCoda(array, 0, extend.Length - 1, language);
			return array;
		}
		if (extend.Length != 0 && array2.Length != 0)
		{
			array[0] = string.Join(" ", array2);
		}
		return array;
	}

	private static void MoveCoda(IList<string> syllables, int start, int last, int language)
	{
		string[] array = syllables[start].Split(' ', StringSplitOptions.RemoveEmptyEntries);
		int num = Array.FindLastIndex(array, (string token) => IsVowel(language, token));
		if (num >= 0 && num != array.Length - 1)
		{
			syllables[start] = string.Join(" ", array[..(num + 1)]);
			syllables[last] = "- " + string.Join(" ", array[(num + 1)..]);
		}
	}

	private static string[] AssignEnglish(string[] syllables, bool[] extend)
	{
		string[] array = Enumerable.Repeat("-", extend.Length).ToArray();
		int[] array2 = (from i in Enumerable.Range(0, extend.Length)
			where i == 0 || !extend[i]
			select i).ToArray();
		int num = Math.Min(array2.Length, syllables.Length);
		for (int num2 = 0; num2 < num; num2++)
		{
			int num3 = array2[num2];
			int num4 = ((num2 + 1 == num) ? extend.Length : array2[num2 + 1]);
			array[num3] = ((num2 + 1 == num) ? string.Join(" ", syllables.Skip(num2)) : syllables[num2]);
			if (num4 > num3 + 1)
			{
				MoveCoda(array, num3, num4 - 1, 1);
			}
		}
		return array;
	}

	public static string[]? Syllables(string lyric, int language, string nativeDirectory)
	{
		return language switch
		{
			0 => JapaneseSyllables(lyric), 
			1 => EnglishSyllables(lyric.Trim(), nativeDirectory), 
			4 => ChineseSyllables(lyric), 
			_ => throw new ArgumentOutOfRangeException("language"), 
		};
	}

	private static string[]? JapaneseSyllables(string lyric)
	{
		string text = new string((from c2 in lyric.ToLowerInvariant()
			where (c2 != ' ' && c2 != '\u3000') || 1 == 0
			select (c2 >= 'ァ' && c2 <= 'ヶ' && c2 != 'ヴ' && c2 != 'ヵ' && c2 != 'ヶ') ? ((char)(c2 - 96)) : c2).ToArray());
		if (text.Length == 0)
		{
			return null;
		}
		List<string> list = new List<string>();
		bool flag = false;
		bool flag2 = false;
		int num = 0;
		while (num < text.Length)
		{
			int num2 = Math.Min(4, text.Length - num);
			while (num2 > 0)
			{
				string text2 = text.Substring(num, num2);
				string value;
				if (text2 == "-")
				{
					value = "-";
				}
				else if (num2 <= 2 && ((num2 == 2) ? KanaPairs : Kana).TryGetValue(text2, out value))
				{
					flag = true;
				}
				else
				{
					if (!Romaji.TryGetValue(text2, out value))
					{
						num2--;
						continue;
					}
					flag2 = true;
				}
				list.Add(value);
				num += num2;
				break;
			}
			if (num2 == 0)
			{
				return null;
			}
		}
		bool flag3 = flag2 && !flag;
		if (!flag3)
		{
			char c = text[0];
			flag3 = (c == 'は' || c == 'へ') && text.Substring(1).All((char c2) => c2 == 'ー');
		}
		if (!flag3)
		{
			return new string[1] { string.Join(" ", list) };
		}
		return list.ToArray();
	}

	internal static string NormalizeEnglishHint(string hint)
	{
		return string.Join(" ", VocaloidEnglishG2p.CleanStudioHint(hint, v7: true).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select((string token) =>
		{
			bool flag;
			switch (token.ToLowerInvariant())
			{
			case "dx":
			case "dr":
			case "tr":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return (!flag) ? token : PhonemeConversion.FromArpabet(token);
		}));
	}

	private static string[]? EnglishSyllables(string word, string nativeDirectory)
	{
		if (word.Length == 0)
		{
			return null;
		}
		string[] array = word.Split('-');
		string[] array2 = array.Where((string part) => part.Length > 0).ToArray();
		if (array2.Length == 0)
		{
			return new string[1] { "-" };
		}
		string text = string.Join("-", array2);
		string text2 = null;
		if ((text.StartsWith('[') && text.EndsWith(']') && text.Length >= 2) || VocaloidEnglishG2p.IsPhoneticString(text))
		{
			text2 = NormalizeEnglishHint(text);
		}
		if (text2 == null && File.Exists(Path.Combine(nativeDirectory, "G2PAManager_ENG.dll")))
		{
			try
			{
				text2 = EnglishDictionary.Load(nativeDirectory).Find(text.ToLowerInvariant());
			}
			catch
			{
				text2 = null;
			}
		}
		if (text2 == null)
		{
			string[] array3 = VocaloidEnglishG2p.QueryEnglishText(text);
			if (array3 != null)
			{
				text2 = string.Join(" ", array3.Select(PhonemeConversion.FromArpabet));
			}
		}
		if (text2 == null)
		{
			return null;
		}
		List<string> list = SplitEnglish(text2);
		if (array2.Length > 1 && array2.Length != list.Count)
		{
			if (list.Count < array2.Length)
			{
				while (list.Count < array2.Length)
				{
					list.Add("-");
				}
			}
			else
			{
				List<string> list2 = list.Take(array2.Length - 1).ToList();
				list2.Add(string.Join(" ", list.Skip(array2.Length - 1)));
				list = list2;
			}
		}
		List<string> list3 = new List<string>();
		int num = 0;
		string[] array4 = array;
		for (int num2 = 0; num2 < array4.Length; num2++)
		{
			if (array4[num2].Length > 0)
			{
				if (array2.Length == 1)
				{
					list3.AddRange(list);
				}
				else if (num < list.Count)
				{
					list3.Add(list[num]);
				}
				else
				{
					list3.Add("-");
				}
				num++;
			}
			else if (num > 0 || array2.Length > 1 || list.Count == 1)
			{
				list3.Add("-");
			}
		}
		for (int num3 = 0; num3 < list3.Count; num3++)
		{
			if (!(list3[num3] == "-"))
			{
				int num4;
				for (num4 = num3; num4 + 1 < list3.Count && list3[num4 + 1] == "-"; num4++)
				{
				}
				if (num4 > num3)
				{
					MoveCoda(list3, num3, num4, 1);
				}
			}
		}
		if (word[0] != '-')
		{
			return list3.ToArray();
		}
		return new string[1] { string.Join(" ", list3) };
	}

	private static List<string> SplitEnglish(string pronunciation)
	{
		string[] tokens = pronunciation.Split(' ');
		int[] array = (from i in Enumerable.Range(0, tokens.Length)
			where EnglishVowels.Contains(tokens[i])
			select i).ToArray();
		List<string> list = new List<string>();
		int num = 0;
		for (int num2 = 0; num2 + 1 < array.Length; num2++)
		{
			int num3 = array[num2 + 1] - array[num2] - 1;
			int num4 = array[num2] + 1 + ((num3 >= 2) ? 1 : 0);
			list.Add(string.Join(" ", tokens[num..num4]));
			num = num4;
		}
		list.Add(string.Join(" ", tokens[num..]));
		return list;
	}

	private static string[]? ChineseSyllables(string lyric)
	{
		string[] array = lyric.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return null;
		}
		List<string> list = new List<string>();
		string[] array2 = array;
		foreach (string text in array2)
		{
			string text2 = text.Trim('-');
			int num = text.Length - text.TrimStart('-').Length;
			list.AddRange(Enumerable.Repeat("-", num));
			if (text2.Length > 0)
			{
				if (!Chinese.TryGetValue(text2.ToLowerInvariant(), out string value))
				{
					return null;
				}
				list.Add(value);
			}
			list.AddRange(Enumerable.Repeat("-", text.Length - num - text2.Length));
		}
		if (lyric.TrimStart()[0] != '-')
		{
			return list.ToArray();
		}
		return new string[1] { string.Join(" ", list) };
	}
}
