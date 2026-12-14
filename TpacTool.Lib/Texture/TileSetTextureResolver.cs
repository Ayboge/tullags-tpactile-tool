using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Xml;

namespace TpacTool.Lib
{
	public static class TileSetTextureResolver
	{
		private const int EntityOffset = 0x0651B5EA;
		private const int PageOffset = 0x0106088C;
		private const int PageStride = 544;
		private const int Level0Offset = 0xD8;
		private const int HashOffset = 0x01000168;
		private const int HashCount = 6469;
		private const int ChunkSize = 1024 * 1024;
		private const int TileSize = 144;
		private const int TileBorder = 8;
		private const int TileInterior = 128;
		private const int TileTableWidth = 2048;
		private const int TileTableHeight = 512;
		private static readonly string[] TextureNameSuffixes =
		{
			"_base_color", "_diffuse", "_normal", "_specular",
			"_d_4k", "_n_4k", "_s_4k", "_c_4k",
			"_color", "_d", "_n", "_s", "_c"
		};
		private static readonly Dictionary<string, TileSetSource> SourceCache =
			new Dictionary<string, TileSetSource>(StringComparer.OrdinalIgnoreCase);

		public static int Resolve(DirectoryInfo assetsDirectory, IEnumerable<AssetItem> assets)
		{
			if (assetsDirectory == null)
				throw new ArgumentNullException(nameof(assetsDirectory));
			if (assets == null)
				throw new ArgumentNullException(nameof(assets));

			var tilesetDirectory = FindTilesetDirectory(assetsDirectory);
			if (tilesetDirectory == null)
			{
				SetLoadError(assets, "TileSets folder not found. Expected Modules/Native/TileSets.");
				return 0;
			}

			var gtsPath = Path.Combine(tilesetDirectory.FullName, "Bannerlord.gts");
			var validMaterialsPath = Path.Combine(tilesetDirectory.FullName, "ValidMaterials.xml");
			if (!File.Exists(gtsPath) || !File.Exists(validMaterialsPath))
			{
				SetLoadError(assets, "TileSets folder is missing Bannerlord.gts or ValidMaterials.xml.");
				return 0;
			}

			var sourceKey = Path.GetFullPath(gtsPath);
			TileSetSource source;
			try
			{
				lock (SourceCache)
				{
					if (!SourceCache.TryGetValue(sourceKey, out source))
					{
						source = new TileSetSource(tilesetDirectory, File.ReadAllBytes(gtsPath),
							ReadValidMaterials(validMaterialsPath));
						SourceCache.Add(sourceKey, source);
					}
				}
			}
			catch (Exception e) when (e is IOException || e is XmlException ||
				e is ArgumentException || e is InvalidDataException)
			{
				SetLoadError(assets, e.Message);
				return 0;
			}

			var resolved = 0;
			foreach (var asset in assets)
			{
				var texture = asset as Texture;
				if (texture == null || texture.HasPixelData)
					continue;

				var virtualName = FindVirtualName(source.ValidMaterials, texture);
				if (virtualName == null)
				{
					texture.TileSetLoadError = "Texture name was not found in ValidMaterials.xml.";
					continue;
				}
				if (!source.Textures.TryGetValue(virtualName, out var txtr))
				{
					texture.TileSetLoadError = "No matching GTS texture record was found.";
					continue;
				}

				try
				{
					ResolveTexture(source, texture, txtr);
					resolved++;
				}
				catch (Exception e) when (e is IOException || e is InvalidDataException ||
					e is ArgumentException || e is IndexOutOfRangeException ||
					e is OverflowException || e is FormatException)
				{
					texture.TileSetLoadError = e.Message;
					Debug.WriteLine("Could not load TileSet texture " + texture.Name + ": " + e.Message);
				}
			}

			return resolved;
		}

		private static void SetLoadError(IEnumerable<AssetItem> assets, string message)
		{
			foreach (var asset in assets)
			{
				var texture = asset as Texture;
				if (texture != null && !texture.HasPixelData)
					texture.TileSetLoadError = message;
			}
		}

		private static DirectoryInfo FindTilesetDirectory(DirectoryInfo directory)
		{
			for (var current = directory; current != null; current = current.Parent)
			{
				if (File.Exists(Path.Combine(current.FullName, "Bannerlord.gts")))
					return current;

				var directMatch = FindDirectTilesetsDirectory(current);
				if (directMatch != null)
					return directMatch;

				var modules = String.Equals(current.Name, "Modules", StringComparison.OrdinalIgnoreCase)
					? current
					: new DirectoryInfo(Path.Combine(current.FullName, "Modules"));
				if (modules.Exists)
				{
					var moduleMatch = FindModuleTilesetsDirectory(modules);
					if (moduleMatch != null)
						return moduleMatch;
				}
			}
			return null;
		}

		private static DirectoryInfo FindDirectTilesetsDirectory(DirectoryInfo directory)
		{
			foreach (var child in directory.GetDirectories())
			{
				if ((String.Equals(child.Name, "TileSets", StringComparison.OrdinalIgnoreCase) ||
					String.Equals(child.Name, "Tilesets", StringComparison.OrdinalIgnoreCase)) &&
					File.Exists(Path.Combine(child.FullName, "Bannerlord.gts")))
					return child;
			}
			return null;
		}

		private static DirectoryInfo FindModuleTilesetsDirectory(DirectoryInfo modulesDirectory)
		{
			foreach (var moduleDirectory in modulesDirectory.GetDirectories())
			{
				var result = FindDirectTilesetsDirectory(moduleDirectory);
				if (result != null)
					return result;
			}
			return null;
		}

		private static Dictionary<string, string> ReadValidMaterials(string path)
		{
			var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var settings = new XmlReaderSettings
			{
				DtdProcessing = DtdProcessing.Prohibit
			};
			using (var reader = XmlReader.Create(path, settings))
			{
				while (reader.Read())
				{
					if (reader.NodeType != XmlNodeType.Element)
						continue;
					var name = reader.GetAttribute("Name");
					var virtualName = reader.GetAttribute("VirtualName");
					if (!String.IsNullOrWhiteSpace(name) && !String.IsNullOrWhiteSpace(virtualName))
					{
						result[NormalizeName(name)] = virtualName;
						result[NormalizeName(virtualName)] = virtualName;
					}
				}
			}
			return result;
		}

		private static string FindVirtualName(Dictionary<string, string> validMaterials, Texture texture)
		{
			var names = new[] { texture.Name, texture.Source };
			foreach (var name in names)
			{
				if (String.IsNullOrWhiteSpace(name))
					continue;

				var normalized = NormalizeName(name);
				string virtualName;
				if (validMaterials.TryGetValue(normalized, out virtualName))
					return virtualName;

				foreach (var suffix in TextureNameSuffixes)
				{
					if (normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
					{
						var baseName = normalized.Substring(0, normalized.Length - suffix.Length);
						if (validMaterials.TryGetValue(baseName, out virtualName))
							return virtualName;
					}
				}
			}
			return null;
		}

		private static string NormalizeName(string value)
		{
			var normalized = value.Replace('\\', '/');
			var slash = normalized.LastIndexOf('/');
			if (slash >= 0)
				normalized = normalized.Substring(slash + 1);
			var dot = normalized.LastIndexOf('.');
			if (dot > 0)
				normalized = normalized.Substring(0, dot);
			return normalized;
		}

		private static void ResolveTexture(TileSetSource source, Texture texture, Txtr txtr)
		{
			var x0 = checked((int)(txtr.X / TileInterior));
			var y0 = checked((int)(txtr.Y / TileInterior));
			var width = checked((int)(txtr.Width / TileInterior));
			var height = checked((int)(txtr.Height / TileInterior));
			if (width <= 0 || height <= 0 || x0 + width > TileTableWidth ||
				y0 + height > TileTableHeight)
				throw new InvalidDataException("TXTR atlas bounds are invalid.");

			var layers = new List<TileReference>[3];
			var layerCounts = new Dictionary<string, int>[3];
			for (var layer = 0; layer < 3; layer++)
			{
				layers[layer] = new List<TileReference>();
				layerCounts[layer] = new Dictionary<string, int>(StringComparer.Ordinal);
			}

			var pages = new Dictionary<int, GtpPage>();
			for (var y = 0; y < height; y++)
			{
				for (var x = 0; x < width; x++)
				{
					for (var layer = 0; layer < 3; layer++)
					{
						var gridIndex = ((long)(y0 + y) * TileTableWidth + x0 + x) * 3 + layer;
						var tableOffset = checked(Level0Offset + (int)(gridIndex * 4));
						var entityIndex = ReadUInt32(source.Gts, tableOffset);
						if ((entityIndex & 0x80000000) != 0)
							continue;

						var entityOffset = checked(EntityOffset + (int)entityIndex * 12);
						EnsureRange(source.Gts, entityOffset, 12);
						var packedPage = ReadUInt32(source.Gts, entityOffset);
						var tileIndex = ReadUInt16(source.Gts, entityOffset + 4);
						var hi = (int)(packedPage >> 16);
						var pageIndex = (int)(packedPage & 0xFFFF);
						var page = GetPage(source, pages, pageIndex);
						var tile = page.ReadTile(tileIndex, hi);
						var reference = new TileReference(x, y, page, tileIndex, hi, tile);
						layers[layer].Add(reference);
						var format = GetFormatName(source.Formats, tile.Hash);
						if (format != null && tile.Codec == 9)
						{
							int count;
							layerCounts[layer][format] = layerCounts[layer].TryGetValue(format, out count)
								? count + 1 : 1;
						}
					}
				}
			}

			var targetFormat = GetFormatName(texture.Format);
			var selectedLayer = SelectLayer(texture, layers, layerCounts, targetFormat);
			if (selectedLayer < 0)
				throw new InvalidDataException("Could not identify the TileSet layer for this texture.");

			if (targetFormat == null)
			{
				targetFormat = GetDominantFormat(layerCounts[selectedLayer]);
				texture.Format = GetTextureFormat(targetFormat);
			}
			if (targetFormat == null)
				throw new InvalidDataException("TileSet layer has no supported BC1, BC5 or BC7 tiles.");

			var blockBytes = targetFormat == "BC1 " ? 8 : 16;
			var blocksWide = checked(width * (TileInterior / 4));
			var blocksHigh = checked(height * (TileInterior / 4));
			var output = new byte[checked(blocksWide * blocksHigh * blockBytes)];
			var unsupportedTiles = 0;
			foreach (var reference in layers[selectedLayer])
			{
				if (reference.Tile.Codec == 0)
				{
					var flatBlock = EncodeFlatBlock(targetFormat, reference.Tile.Payload);
					if (flatBlock == null)
					{
						unsupportedTiles++;
						continue;
					}
					FillTile(output, blocksWide, blockBytes, reference.X, reference.Y, flatBlock);
					continue;
				}

				var format = GetFormatName(source.Formats, reference.Tile.Hash);
				if (reference.Tile.Codec != 9 || format != targetFormat)
				{
					unsupportedTiles++;
					continue;
				}

				var raw = FastLz1(reference.Tile.Payload);
				var sourceBlockBytes = format == "BC1 " ? 8 : 16;
				var sourceBlocks = TileSize / 4;
				var requiredBytes = sourceBlocks * sourceBlocks * sourceBlockBytes;
				if (raw.Length < requiredBytes)
				{
					unsupportedTiles++;
					continue;
				}
				CopyTileInterior(raw, output, sourceBlocks, blocksWide, blockBytes,
					reference.X, reference.Y);
			}

			if (unsupportedTiles > 0)
			{
				texture.TileSetLoadError = String.Format("Skipped {0} unsupported tiles.", unsupportedTiles);
				Debug.WriteLine(String.Format("Skipped {0} unsupported TileSet tiles in {1}.",
					unsupportedTiles, texture.Name));
			}
			else
			{
				texture.TileSetLoadError = null;
			}

			var outputWidth = checked((uint)(width * TileInterior));
			var outputHeight = checked((uint)(height * TileInterior));
			var pixels = new TexturePixelData
			{
				RawImage = new[] { new[] { output } },
				PrimaryRawImage = output
			};
			var loader = new ExternalLoader<TexturePixelData>(pixels);
			loader.UserData[TexturePixelData.KEY_WIDTH] = (int)outputWidth;
			loader.UserData[TexturePixelData.KEY_HEIGHT] = (int)outputHeight;
			loader.UserData[TexturePixelData.KEY_ARRAY] = 1;
			loader.UserData[TexturePixelData.KEY_MIPMAP] = 1;
			loader.UserData[TexturePixelData.KEY_FORMAT] = texture.Format;
			texture.Width = outputWidth;
			texture.Height = outputHeight;
			texture.ArrayCount = 1;
			texture.MipmapCount = 1;
			texture.TexturePixels = loader;
			texture.TypelessDataSegments.Add(loader);
		}

		private static int SelectLayer(Texture texture, List<TileReference>[] layers,
			Dictionary<string, int>[] layerCounts, string targetFormat)
		{
			var preferredLayer = GetPreferredLayer(texture);
			var bestCount = 0;
			var bestLayer = -1;
			var tied = false;
			var hasFormatCounts = false;
			foreach (var counts in layerCounts)
			{
				if (GetDominantCount(counts) > 0)
					hasFormatCounts = true;
			}
			for (var layer = 0; layer < layerCounts.Length; layer++)
			{
				var count = 0;
				if (targetFormat != null)
				{
					layerCounts[layer].TryGetValue(targetFormat, out count);
					if (!hasFormatCounts)
						count = layers[layer].Count;
				}
				else if (hasFormatCounts)
					count = GetDominantCount(layerCounts[layer]);
				else
					count = layers[layer].Count;

				if (count > bestCount)
				{
					bestCount = count;
					bestLayer = layer;
					tied = false;
				}
				else if (count > 0 && count == bestCount)
				{
					tied = true;
				}
			}

			if (preferredLayer >= 0 && preferredLayer < layerCounts.Length)
			{
				var preferredCount = 0;
				if (targetFormat != null)
				{
					layerCounts[preferredLayer].TryGetValue(targetFormat, out preferredCount);
					if (!hasFormatCounts)
						preferredCount = layers[preferredLayer].Count;
				}
				else if (hasFormatCounts)
					preferredCount = GetDominantCount(layerCounts[preferredLayer]);
				else
					preferredCount = layers[preferredLayer].Count;
				if (preferredCount > 0 && preferredCount == bestCount)
					return preferredLayer;
			}

			return tied ? -1 : bestLayer;
		}

		private static int GetPreferredLayer(Texture texture)
		{
			if (texture.Flags == null)
				return -1;
			if (texture.Flags.Contains("is_bumpmap"))
				return 1;
			if (texture.Flags.Contains("is_specularmap"))
				return 2;
			return -1;
		}

		private static string GetDominantFormat(Dictionary<string, int> counts)
		{
			string result = null;
			var max = 0;
			var tied = false;
			foreach (var pair in counts)
			{
				if (pair.Value > max)
				{
					result = pair.Key;
					max = pair.Value;
					tied = false;
				}
				else if (pair.Value == max)
				{
					tied = true;
				}
			}
			return tied ? null : result;
		}

		private static int GetDominantCount(Dictionary<string, int> counts)
		{
			var max = 0;
			foreach (var pair in counts)
			{
				if (pair.Value > max)
					max = pair.Value;
			}
			return max;
		}

		private static string GetFormatName(Dictionary<uint, string> formats, uint hash)
		{
			string format;
			return formats.TryGetValue(hash, out format) ? format : null;
		}

		private static string GetFormatName(TextureFormat format)
		{
			switch (format)
			{
				case TextureFormat.DXT1:
					return "BC1 ";
				case TextureFormat.BC5:
					return "BC5 ";
				case TextureFormat.BC7:
					return "BC7 ";
				default:
					return null;
			}
		}

		private static TextureFormat GetTextureFormat(string format)
		{
			switch (format)
			{
				case "BC1 ":
					return TextureFormat.DXT1;
				case "BC5 ":
					return TextureFormat.BC5;
				case "BC7 ":
					return TextureFormat.BC7;
				default:
					return TextureFormat.UNKNOWN;
			}
		}

		private static byte[] EncodeFlatBlock(string format, byte[] payload)
		{
			if (format == "BC5 " && payload.Length == 2)
			{
				var block = new byte[16];
				block[0] = block[1] = payload[0];
				block[8] = block[9] = payload[1];
				return block;
			}

			if (format == "BC1 " && payload.Length == 4)
			{
				var block = new byte[8];
				if (payload[3] < 128)
				{
					block[4] = block[5] = block[6] = block[7] = 0xFF;
					return block;
				}
				var color = (ushort)(((payload[0] >> 3) << 11) |
					((payload[1] >> 2) << 5) | (payload[2] >> 3));
				block[0] = block[2] = (byte)color;
				block[1] = block[3] = (byte)(color >> 8);
				return block;
			}

			if (format == "BC7 " && payload.Length == 4)
				return EncodeBc7FlatBlock(payload);
			return null;
		}

		private static byte[] EncodeBc7FlatBlock(byte[] rgba)
		{
			var block = new byte[16];
			var bit = 0;
			var pbit = ChooseBc7Pbit(rgba);
			WriteBits(block, ref bit, 0, 6);
			WriteBits(block, ref bit, 1, 1);
			for (var channel = 0; channel < 4; channel++)
			{
				var value = rgba[channel];
				var endpoint = Math.Max(0, Math.Min(127, (value - pbit) / 2));
				WriteBits(block, ref bit, endpoint, 7);
				WriteBits(block, ref bit, endpoint, 7);
			}
			WriteBits(block, ref bit, pbit, 1);
			WriteBits(block, ref bit, pbit, 1);
			WriteBits(block, ref bit, 0, 3);
			for (var i = 1; i < 16; i++)
				WriteBits(block, ref bit, 0, 4);
			return block;
		}

		private static int ChooseBc7Pbit(byte[] rgba)
		{
			var error0 = 0;
			var error1 = 0;
			for (var i = 0; i < 4; i++)
			{
				var value0 = Math.Min(254, (rgba[i] / 2) * 2);
				var value1 = Math.Min(255, ((rgba[i] + 1) / 2) * 2 + 1);
				error0 += (rgba[i] - value0) * (rgba[i] - value0);
				error1 += (rgba[i] - value1) * (rgba[i] - value1);
			}
			return error1 < error0 ? 1 : 0;
		}

		private static void WriteBits(byte[] output, ref int bit, int value, int bitCount)
		{
			for (var i = 0; i < bitCount; i++, bit++)
			{
				if (((value >> i) & 1) != 0)
					output[bit >> 3] |= (byte)(1 << (bit & 7));
			}
		}

		private static void FillTile(byte[] output, int outputBlocksWide, int blockBytes,
			int tileX, int tileY, byte[] block)
		{
			var tileBlocks = TileInterior / 4;
			for (var y = 0; y < tileBlocks; y++)
			{
				for (var x = 0; x < tileBlocks; x++)
				{
					var offset = (((tileY * tileBlocks + y) * outputBlocksWide) +
						tileX * tileBlocks + x) * blockBytes;
					Buffer.BlockCopy(block, 0, output, offset, blockBytes);
				}
			}
		}

		private static void CopyTileInterior(byte[] source, byte[] output, int sourceBlocksWide,
			int outputBlocksWide, int blockBytes, int tileX, int tileY)
		{
			var interiorBlocks = TileInterior / 4;
			var borderBlocks = TileBorder / 4;
			for (var y = 0; y < interiorBlocks; y++)
			{
				var sourceOffset = ((y + borderBlocks) * sourceBlocksWide + borderBlocks) * blockBytes;
				var outputOffset = ((tileY * interiorBlocks + y) * outputBlocksWide +
					tileX * interiorBlocks) * blockBytes;
				Buffer.BlockCopy(source, sourceOffset, output, outputOffset,
					interiorBlocks * blockBytes);
			}
		}

		private static byte[] FastLz1(byte[] source)
		{
			if (source.Length == 0)
				throw new InvalidDataException("Empty FastLZ tile.");
			var output = new List<byte>();
			var input = 0;
			var control = source[input++] & 31;
			while (true)
			{
				if (control >= 32)
				{
					var length = (control >> 5) - 1;
					var offset = (control & 31) << 8;
					if (length == 6)
					{
						EnsureRange(source, input, 1);
						length += source[input++];
					}
					EnsureRange(source, input, 1);
					offset += source[input++];
					var reference = output.Count - offset - 1;
					if (reference < 0)
						throw new InvalidDataException("Invalid FastLZ back-reference.");
					for (var i = 0; i < length + 3; i++)
					{
						if (output.Count >= 1024 * 1024)
							throw new InvalidDataException("FastLZ tile expands beyond the supported size.");
						output.Add(output[reference + i]);
					}
				}
				else
				{
					control++;
					EnsureRange(source, input, control);
					if (output.Count + control > 1024 * 1024)
						throw new InvalidDataException("FastLZ tile expands beyond the supported size.");
					for (var i = 0; i < control; i++)
						output.Add(source[input++]);
				}

				if (input >= source.Length)
					break;
				control = source[input++];
			}
			return output.ToArray();
		}

		private static GtpPage GetPage(TileSetSource source, Dictionary<int, GtpPage> pages, int pageIndex)
		{
			GtpPage page;
			if (pages.TryGetValue(pageIndex, out page))
				return page;
			var pageName = ReadPageName(source.Gts, pageIndex);
			var path = Path.Combine(source.PagesDirectory.FullName, pageName);
			if (!File.Exists(path))
				throw new FileNotFoundException("TileSet page not found: " + path, path);
			page = new GtpPage(File.ReadAllBytes(path));
			pages.Add(pageIndex, page);
			return page;
		}

		private static string ReadPageName(byte[] gts, int pageIndex)
		{
			var offset = checked(PageOffset + pageIndex * PageStride);
			EnsureRange(gts, offset, 512);
			var value = Encoding.Unicode.GetString(gts, offset, 512);
			var end = value.IndexOf('\0');
			if (end >= 0)
				value = value.Substring(0, end);
			value = value.Replace('\\', '/');
			var slash = value.LastIndexOf('/');
			return slash >= 0 ? value.Substring(slash + 1) : value;
		}

		private static Dictionary<uint, string> ReadFormats(byte[] gts)
		{
			var result = new Dictionary<uint, string>();
			for (var i = 0; i < HashCount; i++)
			{
				var offset = checked(HashOffset + i * 20);
				EnsureRange(gts, offset, 20);
				var hash = ReadUInt32(gts, offset);
				var codec = ReadUInt32(gts, offset + 4);
				var length = ReadUInt32(gts, offset + 8);
				var pointer = ReadUInt32(gts, offset + 12);
				if (codec != 9 || length != 56 || pointer > Int32.MaxValue ||
					(long)pointer + 48 > gts.Length)
					continue;
				result[hash] = Encoding.ASCII.GetString(gts, (int)pointer + 44, 4);
			}
			return result;
		}

		private static Dictionary<string, Txtr> ReadTextures(byte[] gts)
		{
			var result = new Dictionary<string, Txtr>(StringComparer.Ordinal);
			const int start = 0x01137B0C;
			var end = Math.Min(gts.Length, start + 0x6000000);
			for (var i = start; i + 12 <= end; i++)
			{
				if (gts[i] != (byte)'T' || gts[i + 1] != (byte)'X' ||
					gts[i + 2] != (byte)'T' || gts[i + 3] != (byte)'R' ||
					gts[i + 4] != 1 || gts[i + 5] != 1)
					continue;

				var record = new Txtr();
				var position = i + 12;
				while (position + 8 <= end)
				{
					var tag = Encoding.ASCII.GetString(gts, position, 4);
					if (!IsTxtrTag(tag))
						break;
					var length = ReadUInt16(gts, position + 6);
					EnsureRange(gts, position + 8, length);
					var data = position + 8;
					switch (tag)
					{
						case "NAME":
							record.Name = Encoding.Unicode.GetString(gts, data, length).TrimEnd('\0');
							break;
						case "WDTH":
							record.Width = ReadUInt32(gts, data);
							break;
						case "HGHT":
							record.Height = ReadUInt32(gts, data);
							break;
						case "XXXX":
							record.X = ReadUInt32(gts, data);
							break;
						case "YYYY":
							record.Y = ReadUInt32(gts, data);
							break;
					}
					position += 8 + ((length + 3) & ~3);
				}
				if (!String.IsNullOrEmpty(record.Name) && record.Width > 0 && record.Height > 0)
					result[record.Name] = record;
				i = Math.Max(i, position - 1);
			}
			return result;
		}

		private static bool IsTxtrTag(string tag)
		{
			return tag == "NAME" || tag == "WDTH" || tag == "HGHT" ||
				tag == "XXXX" || tag == "YYYY" || tag == "ADDR" ||
				tag == "SRGB" || tag == "THMB";
		}

		private static uint ReadUInt32(byte[] data, int offset)
		{
			EnsureRange(data, offset, 4);
			return (uint)(data[offset] | data[offset + 1] << 8 |
				data[offset + 2] << 16 | data[offset + 3] << 24);
		}

		private static ushort ReadUInt16(byte[] data, int offset)
		{
			EnsureRange(data, offset, 2);
			return (ushort)(data[offset] | data[offset + 1] << 8);
		}

		private static void EnsureRange(byte[] data, int offset, int length)
		{
			if (offset < 0 || length < 0 || (long)offset + length > data.Length)
				throw new InvalidDataException("Unexpected end of TileSet data.");
		}

		private sealed class TileSetSource
		{
			public readonly DirectoryInfo PagesDirectory;
			public readonly byte[] Gts;
			public readonly Dictionary<string, string> ValidMaterials;
			public readonly Dictionary<uint, string> Formats;
			public readonly Dictionary<string, Txtr> Textures;

			public TileSetSource(DirectoryInfo directory, byte[] gts,
				Dictionary<string, string> validMaterials)
			{
				PagesDirectory = new DirectoryInfo(Path.Combine(directory.FullName, "pages"));
				Gts = gts;
				ValidMaterials = validMaterials;
				Formats = ReadFormats(gts);
				Textures = ReadTextures(gts);
			}
		}

		private sealed class Txtr
		{
			public string Name;
			public uint Width;
			public uint Height;
			public uint X;
			public uint Y;
		}

		private sealed class TileReference
		{
			public readonly int X;
			public readonly int Y;
			public readonly GtpPage Page;
			public readonly int TileIndex;
			public readonly int Hi;
			public readonly GtpTile Tile;

			public TileReference(int x, int y, GtpPage page, int tileIndex, int hi, GtpTile tile)
			{
				X = x;
				Y = y;
				Page = page;
				TileIndex = tileIndex;
				Hi = hi;
				Tile = tile;
			}
		}

		private sealed class GtpTile
		{
			public readonly uint Codec;
			public readonly uint Hash;
			public readonly byte[] Payload;

			public GtpTile(uint codec, uint hash, byte[] payload)
			{
				Codec = codec;
				Hash = hash;
				Payload = payload;
			}
		}

		private sealed class GtpPage
		{
			private readonly byte[] _data;
			private readonly Dictionary<int, int[]> _chunks = new Dictionary<int, int[]>();

			public GtpPage(byte[] data)
			{
				_data = data;
			}

			public GtpTile ReadTile(int tileIndex, int hi)
			{
				var offsets = GetChunk(hi, out var baseOffset);
				if (tileIndex < 0 || tileIndex >= offsets.Length)
					throw new InvalidDataException("Tile index is outside the GTP chunk.");
				var offset = checked(baseOffset + offsets[tileIndex]);
				EnsureRange(_data, offset, 12);
				var codec = ReadUInt32(_data, offset);
				var hash = ReadUInt32(_data, offset + 4);
				var size = ReadUInt32(_data, offset + 8);
				if (size > Int32.MaxValue)
					throw new InvalidDataException("Tile payload is too large.");
				EnsureRange(_data, offset + 12, (int)size);
				var payload = new byte[(int)size];
				Buffer.BlockCopy(_data, offset + 12, payload, 0, (int)size);
				return new GtpTile(codec, hash, payload);
			}

			private int[] GetChunk(int hi, out int baseOffset)
			{
				int[] offsets;
				baseOffset = checked(hi * ChunkSize);
				if (_chunks.TryGetValue(hi, out offsets))
					return offsets;
				if (baseOffset >= _data.Length)
					throw new InvalidDataException("GTP chunk is missing.");

				uint count;
				if (hi == 0)
				{
					count = ReadUInt32(_data, 0x18);
					var first = ReadUInt32(_data, 0x1C);
					if (count == 0 || count > Int32.MaxValue)
						throw new InvalidDataException("Invalid first GTP chunk tile count.");
					offsets = new int[(int)count];
					offsets[0] = CheckedOffset(first);
					for (var i = 1; i < offsets.Length; i++)
						offsets[i] = CheckedOffset(ReadUInt32(_data, checked(0x20 + (i - 1) * 4)));
				}
				else
				{
					count = ReadUInt32(_data, baseOffset);
					if (count == 0 || count > Int32.MaxValue)
						throw new InvalidDataException("Invalid GTP chunk tile count.");
					EnsureRange(_data, baseOffset + 4, checked((int)count * 4));
					offsets = new int[(int)count];
					for (var i = 0; i < offsets.Length; i++)
						offsets[i] = CheckedOffset(ReadUInt32(_data, checked(baseOffset + 4 + i * 4)));
				}
				_chunks.Add(hi, offsets);
				return offsets;
			}

			private static int CheckedOffset(uint offset)
			{
				if (offset > Int32.MaxValue)
					throw new InvalidDataException("Invalid GTP tile offset.");
				return (int)offset;
			}
		}
	}
}
