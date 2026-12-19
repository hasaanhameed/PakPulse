using Microsoft.Extensions.Options;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;
using PakPulse.Core.Embeddings;

namespace PakPulse.Infrastructure.Embeddings;

/// <summary>Settings from the "Embeddings" section of configuration.</summary>
public class EmbeddingOptions
{
    /// <summary>Folder holding model.onnx and sentencepiece.bpe.model, downloaded once from
    /// huggingface.co/intfloat/multilingual-e5-small (onnx folder). Kept outside the repo. "~" means the user's home folder.</summary>
    public string ModelDir { get; set; } = "~/.pakpulse/models/multilingual-e5-small";

    public int BatchSize { get; set; } = 32;

    /// <summary>Longer texts are cut to this many tokens. Tweets are far shorter.</summary>
    public int MaxTokens { get; set; } = 256;
}

/// <summary>
/// Runs the open-source multilingual-e5-small model (384 numbers per text) on this computer with ONNX Runtime.
/// Free, no API calls. Steps: split text into word pieces, run the model, average the word-piece vectors, scale to length 1.
/// Registered as a singleton: loading the 470 MB model is slow, so it happens once, on first use.
/// </summary>
public sealed class E5Embedder(IOptions<EmbeddingOptions> options) : IEmbedder, IDisposable
{
    // XLM-RoBERTa's ids (what the model expects) are the SentencePiece ids shifted by one, with these special tokens.
    private const int Bos = 0, Pad = 1, Eos = 2, Unk = 3;

    private readonly Lazy<(InferenceSession Session, SentencePieceTokenizer Tokenizer)> _model = new(() => Load(options.Value));

    public string Model => "intfloat/multilingual-e5-small";

    public Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        var result = new float[texts.Count][];
        for (int start = 0; start < texts.Count; start += o.BatchSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = texts.Skip(start).Take(o.BatchSize).ToList();
            var vectors = EmbedBatch(batch, o.MaxTokens);
            vectors.CopyTo(result, start);
        }
        return Task.FromResult(result);
    }

    private float[][] EmbedBatch(List<string> texts, int maxTokens)
    {
        var (session, tokenizer) = _model.Value;

        // e5 expects "query: " in front of the text for similarity and clustering tasks (see the model card).
        var ids = texts.Select(t => Tokenize(tokenizer, "query: " + t, maxTokens)).ToList();
        int length = ids.Max(x => x.Length);

        var inputIds = new DenseTensor<long>([texts.Count, length]);
        var mask = new DenseTensor<long>([texts.Count, length]);
        for (int i = 0; i < ids.Count; i++)
            for (int j = 0; j < length; j++)
            {
                inputIds[i, j] = j < ids[i].Length ? ids[i][j] : Pad;
                mask[i, j] = j < ids[i].Length ? 1 : 0;
            }

        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input_ids", inputIds),
            NamedOnnxValue.CreateFromTensor("attention_mask", mask),
        };
        if (session.InputMetadata.ContainsKey("token_type_ids"))
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>([texts.Count, length])));

        using var outputs = session.Run(inputs);
        var hidden = outputs.First().AsTensor<float>();   // [texts, tokens, 384]
        int dims = hidden.Dimensions[2];

        // Mean pooling: average the vectors of the real tokens (mask = 1), then scale the result to length 1.
        var result = new float[texts.Count][];
        for (int i = 0; i < texts.Count; i++)
        {
            var v = new float[dims];
            int count = ids[i].Length;
            for (int j = 0; j < count; j++)
                for (int d = 0; d < dims; d++)
                    v[d] += hidden[i, j, d];
            float norm = MathF.Sqrt(v.Sum(x => x * x));
            for (int d = 0; d < dims; d++) v[d] /= norm;
            result[i] = v;
        }
        return result;
    }

    private static long[] Tokenize(SentencePieceTokenizer tokenizer, string text, int maxTokens)
    {
        var pieces = tokenizer.EncodeToIds(text, false, false);
        var ids = new List<long>(Math.Min(pieces.Count, maxTokens - 2) + 2) { Bos };
        foreach (int id in pieces.Take(maxTokens - 2))
            ids.Add(id == 0 ? Unk : id + 1);   // SentencePiece's unknown is 0; everything else moves up by one
        ids.Add(Eos);
        return [.. ids];
    }

    private static (InferenceSession, SentencePieceTokenizer) Load(EmbeddingOptions o)
    {
        var dir = o.ModelDir.StartsWith('~')
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), o.ModelDir[1..].TrimStart('/', '\\'))
            : o.ModelDir;
        var modelPath = Path.Combine(dir, "model.onnx");
        var tokenizerPath = Path.Combine(dir, "sentencepiece.bpe.model");
        if (!File.Exists(modelPath) || !File.Exists(tokenizerPath))
            throw new FileNotFoundException($"Embedding model not found in {dir}. Download model.onnx and sentencepiece.bpe.model " +
                                            "from huggingface.co/intfloat/multilingual-e5-small (onnx folder) into it.");

        using var stream = File.OpenRead(tokenizerPath);
        var tokenizer = SentencePieceTokenizer.Create(stream, false, false);   // no start/end tokens: Tokenize adds the model's own
        return (new InferenceSession(modelPath), tokenizer);
    }

    public void Dispose()
    {
        if (_model.IsValueCreated) _model.Value.Session.Dispose();
    }
}
