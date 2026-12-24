using AutoMapper.Execution;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using Microsoft.AspNetCore.WebUtilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;
using MimeKit;

namespace EtheriT.Coker.Application.Common
{
    public class StringHandler
    {
        private static readonly Regex RxHtmlFirstImage = new("(?:src=[\\S]*quot;)[\\S]*(?:quot;)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // 沒有指定圖片的 <img> 全站共用這個檔案，內容就是 GrapesJS 的佔位圖（MVC 與前台的 wwwroot/images 各有一份）。
        internal const string EmptyImagePath = "/images/set_image.svg";

        // GrapesJS 的 data: 佔位圖與共用空圖視為沒有圖，讓前台套用缺圖處理。
        internal static string ExtractHtmlMainImage(string? html)
        {
            var src = RxHtmlFirstImage.Match(html ?? "").Value
                .Replace("quot;", "").Replace("src=&", "").Replace("&", "").Replace("amp;", "");
            return src.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || src == EmptyImagePath ? "" : src;
        }

        public string HtmlDecode(string? html) {
            string output;
            if (html == null) output = "";
            else
            {
                output = HttpUtility.HtmlDecode(html);
                if (output.IndexOf("&amp;") >= 0)
                {
                    output = HtmlDecode(output);
                }
            }
            return output;
        }
        public string HtmlEncode(string? html)
        {
            string output = HtmlDecode(html);
            return HttpUtility.HtmlEncode(output);
        }
        public string MaskName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            name = name.Trim();

            // 不可用 char/Substring(..., 1) 切姓名；emoji、罕見字及組合字元可能由
            // 多個 UTF-16 code unit 組成，切半後序列化會顯示成 replacement character (�)。
            var textElementIndexes = StringInfo.ParseCombiningCharacters(name);
            if (textElementIndexes.Length == 1) return "○";

            var first = StringInfo.GetNextTextElement(name, textElementIndexes[0]);
            if (textElementIndexes.Length == 2) return first + "○";

            var last = StringInfo.GetNextTextElement(name, textElementIndexes[^1]);
            return first + "○" + last;
        }

        public string MaskCellPhone(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone)) return "";
            phone = phone.Trim();
            if (phone.Length < 7) return "***";
            return phone.Substring(0, 3) + "****" + phone.Substring(phone.Length - 3);
        }

        public string MaskTelPhone(string? tel)
        {
            if (string.IsNullOrWhiteSpace(tel)) return "";
            tel = tel.Trim();

            // 支援格式：區碼-號碼、或沒有 '-' 的情況
            var idx = tel.IndexOf("-");
            if (idx < 0)
                return "***"; // 或者保留前 2~3 碼，看你資安規格

            // 保留到 idx+3（區碼+後兩碼）再遮蔽，避免越界
            var keep = Math.Min(tel.Length, idx + 3);
            return tel.Substring(0, keep) + "***";
        }

        public string MaskEmail(string? email)
        {
            if (string.IsNullOrWhiteSpace(email)) return "";
            email = email.Trim();

            var at = email.IndexOf("@", StringComparison.Ordinal);
            if (at <= 0) return "***";

            if (at <= 2) return "***" + email.Substring(at);

            // 前兩碼 + *** + @ 前一碼開始（你原本 Controller 的精神）
            return email.Substring(0, 2) + "***" + email.Substring(at - 1);
        }

        public string MaskAddress(string? address)
        {
            if (string.IsNullOrWhiteSpace(address)) return "";
            var trimmed = address.Trim();
            var normalized = Regex.Replace(trimmed, @"\s+", "");

            // 台灣地址只保留縣市與行政區，其餘路、街、巷、弄、號與樓層全部遮蔽。
            var administrativeArea = Regex.Match(
                normalized,
                @"^(.{2,3}[縣市].{1,4}(?:區|鄉|鎮|市))");
            if (administrativeArea.Success)
                return administrativeArea.Groups[1].Value + "***";

            // 非台灣地址若能以空白辨識單字，只保留第一個單字。
            var words = Regex.Split(trimmed, @"[\s　]+")
                .Where(word => !string.IsNullOrWhiteSpace(word))
                .ToArray();
            if (words.Length > 1)
                return words[0] + "***";

            // 無法區分單字時只保留前六個文字元素，並避免切斷 emoji 或組合字元。
            var textElementIndexes = StringInfo.ParseCombiningCharacters(normalized);
            if (textElementIndexes.Length <= 6) return "***";
            return normalized.Substring(0, textElementIndexes[6]) + "***";
        }

        public string NormalizeKeyword(string? keyword)
        {
            return string.IsNullOrWhiteSpace(keyword) ? "" : keyword.Trim();
        }

        public string RandonCode(RandomStringType type,int length ) { 
            string str = string.Empty;
            switch (type) {
                case RandomStringType.數字:
                    str = RandonNumCode(length);
					break;
				case RandomStringType.英文小寫:
					str = RandonWordCode(length).ToLower();
					break;
				case RandomStringType.英文大寫:
					str = RandonWordCode(length).ToUpper();
					break;
                case RandomStringType.數字加英文小寫:
                    for (int i=0; i<length ; i++) {
                        int c = RandomNum(max: 1);
                        switch (c) { 
                            case 0:
                                str += RandonNumCode(1);
								break;
                            case 1:
								str += RandonWordCode(1).ToLower();
								break;
                        }
					}
					break;
				case RandomStringType.數字加英文大小寫:
					for (int i = 0; i < length; i++)
					{
						int c = RandomNum(0, 2);
						switch (c)
						{
							case 0:
								str += RandonNumCode(1);
								break;
							case 1:
								str += RandonWordCode(1).ToLower();
								break;
							case 2:
								str += RandonWordCode(1).ToUpper();
								break;
						}
					}
					break;
				case RandomStringType.數字加英文大小寫及符號:
					for (int i = 0; i < length; i++)
					{
						int c = RandomNum(0, 3);
						switch (c)
						{
							case 0:
								str += RandonNumCode(1);
								break;
							case 1:
								str += RandonWordCode(1).ToLower();
								break;
							case 2:
								str += RandonWordCode(1).ToUpper();
								break;
							case 3:
								str += RandonPunctuationCode(1);
								break;
						}
					}
					break;
			}
            return str;
        }
        private string RandonNumCode(int length) {
            if (length <= 0)
                throw new ArgumentException("Length must be a positive integer.");

            // 使用 RandomNumberGenerator 生成隨機數字
            byte[] randomNumber = new byte[length];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(randomNumber);
            }

            // 將隨機數字轉換為字串
            string randomNumStr = string.Empty;
            foreach (byte b in randomNumber)
            {
                // 轉換為 0-9 的數字
                randomNumStr += (b % 10).ToString();
            }

            // 確保結果的長度符合要求
            return randomNumStr.Substring(0, length);
        }
        public int RandomNum(int min = 0, int max = int.MaxValue)
        {
            if (min >= max)
                throw new ArgumentException("Max must be greater than Min.");

            // 使用 RandomNumberGenerator 生成隨機整數
            byte[] randomNumber = new byte[4]; // 4 bytes for an integer
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(randomNumber);
            }

            // 轉換為無符號整數
            uint randomValue = BitConverter.ToUInt32(randomNumber, 0);
            // 返回介於 min 和 max 之間的整數
            return (int)(randomValue % (max - min)) + min;
        }
        private string RandonWordCode(int length)
		{
			string str = string.Empty;
            for (int i = 0;i<length ;i++) {
				str += (char)('A' + (char)(int.Parse(RandonNumCode(2)) % 26));
			}
			return str;
		}
		private string RandonPunctuationCode(int length)
		{
			string PunctuationList = @"~!@#$%^&*()_+{}|:""<>?-=,./;'[]";
			string str = string.Empty;
			for (int i = 0; i < length; i++)
			{
				str += PunctuationList[RandomNum(0, PunctuationList.Length)];
			}
			return str;
		}
        public string RemoveQueryParam(string rawUrl, params string[] keysToRemove)
        {
            var uri = new Uri(Uri.UnescapeDataString(rawUrl));
            var queryParams = QueryHelpers.ParseQuery(uri.Query);
            var cleaned = queryParams
                .Where(kv => !keysToRemove.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                .ToDictionary(kv => kv.Key, kv => kv.Value.ToString());

            return QueryHelpers.AddQueryString(uri.GetLeftPart(UriPartial.Path), cleaned);
        }
        public List<long> ParseCsvIds(string? csv)
        {
            if (string.IsNullOrWhiteSpace(csv)) return new List<long>();
            var list = new List<long>();
            foreach (var token in csv.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (long.TryParse(token.Trim(), out var id)) list.Add(id);
            return list;
        }
        public string ResolveUploadPath(string value, string orgName)
        {
            if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(orgName))
                return value ?? "";

            return value
                .Replace("\"/upload/", $"\"/upload/{orgName}/")
                .Replace("'/upload/", $"'/upload/{orgName}/")
                .Replace("url(/upload/", $"url(/upload/{orgName}/")
                .Replace("url('/upload/", $"url('/upload/{orgName}/")
                .Replace("url(\"/upload/", $"url(\"/upload/{orgName}/");
        }
        public string ResolveFrontUploadPath(string value, string orgName)
        {
            if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(orgName))
            {
                return value ?? "";
            }

            return value.Replace($"/upload/{orgName}/", "/upload/");
        }

        public bool TryNormalizeEmail(string? email, out string normalizedEmail)
        {
            normalizedEmail = "";

            if (string.IsNullOrWhiteSpace(email))
                return false;

            email = email.Trim();

            if (!MailboxAddress.TryParse(email, out var mailbox))
                return false;

            if (string.IsNullOrWhiteSpace(mailbox.Address))
                return false;

            normalizedEmail = mailbox.Address.Trim();
            return true;
        }

        public bool IsValidEmail(string? email)
        {
            return TryNormalizeEmail(email, out _);
        }
    }
}
