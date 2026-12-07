using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// What a graphics pipeline draws into and how. The defaults describe the simplest case: triangles
/// into nothing at all, so set at least one of the attachment formats.
/// </summary>
public readonly record struct GraphicsPipelineOptions
{
    public GraphicsPipelineOptions()
    {
    }

    public PrimitiveTopology Topology { get; init; } = PrimitiveTopology.TriangleList;

    /// <summary>Format of the colour attachment, or <see cref="Format.Undefined"/> for none (depth only).</summary>
    public Format ColorFormat { get; init; } = Format.Undefined;

    /// <summary>
    /// Format of the depth attachment, or <see cref="Format.Undefined"/> for none. With one, fragments
    /// are depth tested (nearer or equal wins) and written.
    /// </summary>
    public Format DepthFormat { get; init; } = Format.Undefined;

    /// <summary>Samples per pixel of the attachments.</summary>
    public SampleCountFlags Samples { get; init; } = SampleCountFlags.Count1Bit;

    /// <summary>
    /// Turns the alpha a fragment outputs into the share of the pixel's samples it covers, which
    /// fades geometry thinner than a pixel instead of letting it flicker. Needs multisampling.
    /// </summary>
    public bool AlphaToCoverage { get; init; }

    /// <summary>
    /// Lays what is drawn over what is there by its alpha, instead of replacing it: for things drawn
    /// on top of a finished picture (the user interface).
    /// </summary>
    public bool AlphaBlend { get; init; }

    /// <summary>Depth added per unit of a surface's slope (in depth-buffer steps); keeps shadow maps from shadowing themselves.</summary>
    public float DepthBiasSlope { get; init; }

    /// <summary>Constant depth added to every fragment (in depth-buffer steps).</summary>
    public float DepthBiasConstant { get; init; }
}

/// <summary>Builds pipeline layouts and the kinds of pipeline the renderers use.</summary>
public static unsafe class PipelineFactory
{
    public static PipelineLayout CreateLayout(VulkanContext ctx, params ReadOnlySpan<DescriptorSetLayout> setLayouts) =>
        CreateLayout(ctx, default, 0, setLayouts);

    /// <summary>A layout with a block of push constants: a few bytes set per draw without a buffer.</summary>
    /// <param name="pushConstantStages">Shader stages that read the push constants.</param>
    /// <param name="pushConstantSize">Size of the block in bytes; 0 for none.</param>
    public static PipelineLayout CreateLayout(
        VulkanContext ctx, ShaderStageFlags pushConstantStages, uint pushConstantSize,
        params ReadOnlySpan<DescriptorSetLayout> setLayouts)
    {
        PushConstantRange range = new() { StageFlags = pushConstantStages, Offset = 0, Size = pushConstantSize };
        fixed (DescriptorSetLayout* sets = setLayouts)
        {
            PipelineLayoutCreateInfo info = new()
            {
                SType = StructureType.PipelineLayoutCreateInfo,
                SetLayoutCount = (uint)setLayouts.Length,
                PSetLayouts = sets,
                PushConstantRangeCount = pushConstantSize > 0 ? 1u : 0u,
                PPushConstantRanges = pushConstantSize > 0 ? &range : null,
            };
            ctx.Vk.CreatePipelineLayout(ctx.Device, &info, null, out PipelineLayout layout).Check();
            return layout;
        }
    }

    /// <summary>
    /// A pipeline that draws one screen-covering triangle (3 vertices, no vertex buffer) into a single
    /// colour attachment. Viewport and scissor are dynamic, so resizing never rebuilds it.
    /// </summary>
    public static Pipeline CreateFullscreen(
        VulkanContext ctx, PipelineLayout layout, ReadOnlySpan<byte> vertexSpirv, ReadOnlySpan<byte> fragmentSpirv, Format colorFormat) =>
        CreateGraphics(ctx, layout, vertexSpirv, fragmentSpirv, new GraphicsPipelineOptions { ColorFormat = colorFormat });

    /// <summary>
    /// A pipeline whose vertex shader makes its own vertices from gl_VertexIndex and gl_InstanceIndex
    /// (no vertex buffers), drawing both sides of every triangle. Viewport and scissor are dynamic.
    /// </summary>
    /// <param name="fragmentSpirv">Empty for a depth-only pipeline (shadow maps).</param>
    public static Pipeline CreateGraphics(
        VulkanContext ctx, PipelineLayout layout, ReadOnlySpan<byte> vertexSpirv, ReadOnlySpan<byte> fragmentSpirv,
        in GraphicsPipelineOptions options)
    {
        Vk vk = ctx.Vk;
        bool hasFragment = !fragmentSpirv.IsEmpty;
        bool hasColor = options.ColorFormat != Format.Undefined;
        bool hasDepth = options.DepthFormat != Format.Undefined;

        ShaderModule vertex = ctx.CreateShaderModule(vertexSpirv);
        ShaderModule fragment = hasFragment ? ctx.CreateShaderModule(fragmentSpirv) : default;
        try
        {
            fixed (byte* entryPoint = "main"u8)
            {
                PipelineShaderStageCreateInfo* stages = stackalloc PipelineShaderStageCreateInfo[2];
                stages[0] = new PipelineShaderStageCreateInfo
                {
                    SType = StructureType.PipelineShaderStageCreateInfo,
                    Stage = ShaderStageFlags.VertexBit,
                    Module = vertex,
                    PName = entryPoint,
                };
                stages[1] = new PipelineShaderStageCreateInfo
                {
                    SType = StructureType.PipelineShaderStageCreateInfo,
                    Stage = ShaderStageFlags.FragmentBit,
                    Module = fragment,
                    PName = entryPoint,
                };

                PipelineVertexInputStateCreateInfo vertexInput = new()
                {
                    SType = StructureType.PipelineVertexInputStateCreateInfo,
                };

                PipelineInputAssemblyStateCreateInfo inputAssembly = new()
                {
                    SType = StructureType.PipelineInputAssemblyStateCreateInfo,
                    Topology = options.Topology,
                };

                PipelineViewportStateCreateInfo viewport = new()
                {
                    SType = StructureType.PipelineViewportStateCreateInfo,
                    ViewportCount = 1,
                    ScissorCount = 1,
                };

                PipelineRasterizationStateCreateInfo rasterization = new()
                {
                    SType = StructureType.PipelineRasterizationStateCreateInfo,
                    PolygonMode = PolygonMode.Fill,
                    CullMode = CullModeFlags.None,
                    FrontFace = FrontFace.CounterClockwise,
                    LineWidth = 1f,
                    DepthBiasEnable = options.DepthBiasSlope != 0f || options.DepthBiasConstant != 0f,
                    DepthBiasSlopeFactor = options.DepthBiasSlope,
                    DepthBiasConstantFactor = options.DepthBiasConstant,
                };

                PipelineMultisampleStateCreateInfo multisample = new()
                {
                    SType = StructureType.PipelineMultisampleStateCreateInfo,
                    RasterizationSamples = options.Samples,
                    AlphaToCoverageEnable = options.AlphaToCoverage,
                };

                PipelineDepthStencilStateCreateInfo depthStencil = new()
                {
                    SType = StructureType.PipelineDepthStencilStateCreateInfo,
                    DepthTestEnable = hasDepth,
                    DepthWriteEnable = hasDepth,
                    DepthCompareOp = CompareOp.LessOrEqual,
                };

                PipelineColorBlendAttachmentState blendAttachment = new()
                {
                    BlendEnable = options.AlphaBlend,
                    SrcColorBlendFactor = BlendFactor.SrcAlpha,
                    DstColorBlendFactor = BlendFactor.OneMinusSrcAlpha,
                    ColorBlendOp = BlendOp.Add,
                    SrcAlphaBlendFactor = BlendFactor.One,
                    DstAlphaBlendFactor = BlendFactor.OneMinusSrcAlpha,
                    AlphaBlendOp = BlendOp.Add,
                    ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit
                                   | ColorComponentFlags.BBit | ColorComponentFlags.ABit,
                };

                PipelineColorBlendStateCreateInfo blend = new()
                {
                    SType = StructureType.PipelineColorBlendStateCreateInfo,
                    AttachmentCount = hasColor ? 1u : 0u,
                    PAttachments = &blendAttachment,
                };

                DynamicState* dynamicStates = stackalloc DynamicState[] { DynamicState.Viewport, DynamicState.Scissor };
                PipelineDynamicStateCreateInfo dynamicState = new()
                {
                    SType = StructureType.PipelineDynamicStateCreateInfo,
                    DynamicStateCount = 2,
                    PDynamicStates = dynamicStates,
                };

                // Dynamic rendering: attachment formats are declared here instead of in a render pass.
                Format colorFormat = options.ColorFormat;
                PipelineRenderingCreateInfo rendering = new()
                {
                    SType = StructureType.PipelineRenderingCreateInfo,
                    ColorAttachmentCount = hasColor ? 1u : 0u,
                    PColorAttachmentFormats = &colorFormat,
                    DepthAttachmentFormat = options.DepthFormat,
                };

                GraphicsPipelineCreateInfo pipelineInfo = new()
                {
                    SType = StructureType.GraphicsPipelineCreateInfo,
                    PNext = &rendering,
                    StageCount = hasFragment ? 2u : 1u,
                    PStages = stages,
                    PVertexInputState = &vertexInput,
                    PInputAssemblyState = &inputAssembly,
                    PViewportState = &viewport,
                    PRasterizationState = &rasterization,
                    PMultisampleState = &multisample,
                    PDepthStencilState = &depthStencil,
                    PColorBlendState = &blend,
                    PDynamicState = &dynamicState,
                    Layout = layout,
                };

                vk.CreateGraphicsPipelines(ctx.Device, default, 1, &pipelineInfo, null, out Pipeline pipeline).Check();
                return pipeline;
            }
        }
        finally
        {
            vk.DestroyShaderModule(ctx.Device, vertex, null);
            if (hasFragment)
            {
                vk.DestroyShaderModule(ctx.Device, fragment, null);
            }
        }
    }

    public static Pipeline CreateCompute(VulkanContext ctx, PipelineLayout layout, ReadOnlySpan<byte> computeSpirv)
    {
        Vk vk = ctx.Vk;
        ShaderModule module = ctx.CreateShaderModule(computeSpirv);
        try
        {
            fixed (byte* entryPoint = "main"u8)
            {
                ComputePipelineCreateInfo info = new()
                {
                    SType = StructureType.ComputePipelineCreateInfo,
                    Stage = new PipelineShaderStageCreateInfo
                    {
                        SType = StructureType.PipelineShaderStageCreateInfo,
                        Stage = ShaderStageFlags.ComputeBit,
                        Module = module,
                        PName = entryPoint,
                    },
                    Layout = layout,
                };

                vk.CreateComputePipelines(ctx.Device, default, 1, &info, null, out Pipeline pipeline).Check();
                return pipeline;
            }
        }
        finally
        {
            vk.DestroyShaderModule(ctx.Device, module, null);
        }
    }
}
