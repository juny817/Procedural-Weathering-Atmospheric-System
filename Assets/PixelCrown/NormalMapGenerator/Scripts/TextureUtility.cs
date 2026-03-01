using System.IO;
using UnityEngine;

namespace PixelCrown
{
    public static class TextureUtility
    {
        public static Texture2D PerformBlurPasses(Texture2D source, Texture2D original, float blurForce, int blurPasses)
        {
            Texture2D blurred = source;

            for (int i = 0; i < blurPasses; i++)
            {
                blurred = TextureUtility.PerformBlur(original, blurred, blurForce);
            }

            return blurred;
        }

        public static Texture2D PerformBlur(Texture2D original, Texture2D source, float blurForce)
        {
            Texture2D blurred = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            int kernelSize = Mathf.CeilToInt(blurForce);

            Color[] sourcePixels = source.GetPixels();
            Color[] originalPixels = original.GetPixels();
            Color[] blurredPixels = new Color[source.width * source.height];

            for (int y = 0; y < source.height; y++)
            {
                for (int x = 0; x < source.width; x++)
                {
                    if (originalPixels[y * source.width + x].a == 0)
                    {
                        blurredPixels[y * source.width + x] = Color.black;
                        continue;
                    }

                    Color average = Color.black;
                    int blurPixelCount = 0;

                    for (int ky = -kernelSize; ky <= kernelSize; ky++)
                    {
                        for (int kx = -kernelSize; kx <= kernelSize; kx++)
                        {
                            int nx = Mathf.Clamp(x + kx, 0, source.width - 1);
                            int ny = Mathf.Clamp(y + ky, 0, source.height - 1);

                            average += sourcePixels[ny * source.width + nx];
                            blurPixelCount++;
                        }
                    }

                    average /= blurPixelCount;
                    blurredPixels[y * source.width + x] = average;
                }
            }

            blurred.SetPixels(blurredPixels);
            blurred.Apply();
            return blurred;
        }

        public static Texture2D LoadTexture(string filePath)
        {
            byte[] fileData = File.ReadAllBytes(filePath);
            Texture2D texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
            texture.LoadImage(fileData);
            return texture;
        }

        public static Texture2D GenerateMaskMap(Texture2D heightMap, float borderWidth, float threshold = 0.05f)
        {
            int width = heightMap.width;
            int height = heightMap.height;
            Texture2D maskMap = new Texture2D(width, height, TextureFormat.RGBA32, false);

            // Convert borderWidth to pixel value if necessary
            int borderPixels = Mathf.RoundToInt(borderWidth);

            // Initialize all pixels to black
            Color black = new Color(0, 0, 0, 1);
            Color white = new Color(1, 1, 1, 1);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    maskMap.SetPixel(x, y, black);
                }
            }

            // Apply a Gaussian blur to smooth the height map
            Texture2D blurredHeightMap = GaussianBlur(heightMap, borderPixels);
            // Texture2D blurredHeightMap = heightMap;

            // Edge detection to find the borders
            for (int y = borderPixels; y < height - borderPixels; y++)
            {
                for (int x = borderPixels; x < width - borderPixels; x++)
                {
                    Color currentPixel = blurredHeightMap.GetPixel(x, y);
                    bool isEdge = false;

                    // Check surrounding pixels within the borderWidth
                    for (int i = -borderPixels; i <= borderPixels; i++)
                    {
                        for (int j = -borderPixels; j <= borderPixels; j++)
                        {
                            if (i == 0 && j == 0)
                                continue;

                            Color neighborPixel = blurredHeightMap.GetPixel(x + i, y + j);

                            // If the difference in grayscale values is above a threshold, it's an edge
                            if (Mathf.Abs(currentPixel.grayscale - neighborPixel.grayscale) > threshold)
                            {
                                isEdge = true;
                                break;
                            }
                        }
                        if (isEdge)
                            break;
                    }

                    if (isEdge)
                    {
                        float heightValue = heightMap.GetPixel(x, y).grayscale;
                        // Add less details and borders where the height map is high
                        if (heightValue < 0.5f)
                        {
                            maskMap.SetPixel(x, y, white);
                        }
                    }
                }
            }
            maskMap = PerformBlur(maskMap, maskMap, borderWidth / 10);

            maskMap.Apply();
            return maskMap;
        }

        private static Texture2D GaussianBlur(Texture2D source, int radius)
        {
            Texture2D blurred = new Texture2D(source.width, source.height);

            float[,] kernel = GenerateGaussianKernel(radius, out float kernelSum);
            int kSize = kernel.GetLength(0);

            for (int y = 0; y < source.height; y++)
            {
                for (int x = 0; x < source.width; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;

                    for (int ky = -radius; ky <= radius; ky++)
                    {
                        for (int kx = -radius; kx <= radius; kx++)
                        {
                            int pixelX = Mathf.Clamp(x + kx, 0, source.width - 1);
                            int pixelY = Mathf.Clamp(y + ky, 0, source.height - 1);
                            Color pixelColor = source.GetPixel(pixelX, pixelY);

                            float kernelValue = kernel[ky + radius, kx + radius];

                            r += pixelColor.r * kernelValue;
                            g += pixelColor.g * kernelValue;
                            b += pixelColor.b * kernelValue;
                            a += pixelColor.a * kernelValue;
                        }
                    }

                    blurred.SetPixel(x, y, new Color(r / kernelSum, g / kernelSum, b / kernelSum, a / kernelSum));
                }
            }

            blurred.Apply();
            return blurred;
        }

        private static float[,] GenerateGaussianKernel(int radius, out float sum)
        {
            int size = radius * 2 + 1;
            float[,] kernel = new float[size, size];
            float sigma = radius / 2.0f;
            sum = 0;

            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    float value = Mathf.Exp(-(x * x + y * y) / (2 * sigma * sigma)) / (2 * Mathf.PI * sigma * sigma);
                    kernel[y + radius, x + radius] = value;
                    sum += value;
                }
            }

            return kernel;
        }



        public static Texture2D GenerateNormalMap(Texture2D heightMap)
        {
            Texture2D normalMap = new Texture2D(heightMap.width, heightMap.height, TextureFormat.RGBA32, false);

            float strength = 1.0f; // Increased strength for a more pronounced effect
            float difference = 0.3f; // 2.0f

            for (int y = 0; y < heightMap.height; y++)
            {
                for (int x = 0; x < heightMap.width; x++)
                {
                    // Sample the height values of the surrounding pixels
                    float heightL = heightMap.GetPixel(x - 1, y).grayscale;
                    float heightR = heightMap.GetPixel(x + 1, y).grayscale;
                    float heightB = heightMap.GetPixel(x, y - 1).grayscale;
                    float heightT = heightMap.GetPixel(x, y + 1).grayscale;

                    // Calculate the normal using central differences
                    Vector3 dx = new Vector3(difference, 0.0f, heightR - heightL);
                    Vector3 dy = new Vector3(0.0f, difference, heightT - heightB);
                    Vector3 normal = Vector3.Cross(dx, dy).normalized;

                    // Map the normal from [-1, 1] to [0, 1] and apply increased strength
                    Color normalColor = new Color(normal.x * 0.5f + 0.5f, normal.y * 0.5f + 0.5f, normal.z * 0.5f + 0.5f, 1.0f);
                    normalColor *= strength;

                    normalMap.SetPixel(x, y, normalColor);
                }
            }

            normalMap.Apply();
            return normalMap;
        }

        public static Texture2D GenerateHeightMap(Texture2D blurred, Texture2D details, float detailsAmount)
        {
            Texture2D heightMap = new Texture2D(blurred.width, blurred.height, TextureFormat.RGBA32, false);

            for (int y = 0; y < blurred.height; y++)
            {
                for (int x = 0; x < blurred.width; x++)
                {
                    Color blurredColor = blurred.GetPixel(x, y);
                    Color detailsColor = details.GetPixel(x, y);

                    // Blend the blurred and details values based on the detailsAmount
                    float heightValue = Mathf.Lerp(blurredColor.grayscale, detailsColor.grayscale, detailsAmount);

                    Color newColor = new Color(heightValue, heightValue, heightValue, 1.0f);
                    heightMap.SetPixel(x, y, newColor);
                }
            }

            heightMap.Apply();
            return heightMap;
        }

        public static Texture2D GenerateDetailsImage(Texture2D original, float blurForce)
        {
            Texture2D detailsImage = new Texture2D(original.width, original.height, TextureFormat.RGBA32, false);

            // Find the darkest and brightest grayscale values
            float darkestValue = float.MaxValue;
            float brightestValue = float.MinValue;

            for (int y = 0; y < original.height; y++)
            {
                for (int x = 0; x < original.width; x++)
                {
                    Color pixelColor = original.GetPixel(x, y);
                    float grayscaleValue = pixelColor.grayscale;

                    if (grayscaleValue < darkestValue)
                    {
                        darkestValue = grayscaleValue;
                    }

                    if (grayscaleValue > brightestValue)
                    {
                        brightestValue = grayscaleValue;
                    }
                }
            }

            // Adjust grayscale values based on darkest and brightest
            float range = brightestValue - darkestValue;

            for (int y = 0; y < original.height; y++)
            {
                for (int x = 0; x < original.width; x++)
                {
                    Color pixelColor = original.GetPixel(x, y);
                    float grayscaleValue = pixelColor.grayscale;

                    // Map grayscale value to range [0, 1]
                    float normalizedValue = (grayscaleValue - darkestValue) / range;

                    // Adjust to emphasize details
                    float adjustedValue = Mathf.Lerp(0.0f, 1.0f, normalizedValue);

                    Color newColor = new Color(adjustedValue, adjustedValue, adjustedValue, 1.0f);
                    detailsImage.SetPixel(x, y, newColor);
                }
            }

            detailsImage.Apply();
            detailsImage = TextureUtility.PerformBlur(original, detailsImage, blurForce);
            return detailsImage;
        }

        public static Texture2D GenerateAlphaMask(Texture2D texture)
        {
            Texture2D alphaMask = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);

            for (int y = 0; y < texture.height; y++)
            {
                for (int x = 0; x < texture.width; x++)
                {
                    float alpha = texture.GetPixel(x, y).a;
                    Color maskColor = new Color(alpha, alpha, alpha, 1.0f);
                    alphaMask.SetPixel(x, y, maskColor);
                }
            }

            alphaMask.Apply();
            return alphaMask;
        }
    }

}

