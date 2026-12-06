using Silk.NET.Vulkan;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>Builds the two kinds of pipeline this renderer uses: full-screen draws and compute.</summary>
internal static unsafe class PipelineFactory
{
    public static PipelineLayout CreateLayout(VulkanContext ctx, params ReadOnlySpan<DescriptorSetLayout> setLayouts)
    {
        fixed (DescriptorSetLayout* sets = setLayouts)
        {
            PipelineLayoutCreateInfo info = new()
            {
                SType = StructureType.PipelineLayoutCreateInfo,
                SetLayoutCount = (uint)setLayouts.Length,
                PSetLayouts = sets,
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
        VulkanContext ctx, PipelineLayout layout, ReadOnlySpan<byte> vertexSpirv, ReadOnlySpan<byte> fragmentSpirv, Format colorFormat)
    {
        Vk vk = ctx.Vk;
        ShaderModule vertex = ctx.CreateShaderModule(vertexSpirv);
        ShaderModule fragment = ctx.CreateShaderModule(fragmentSpirv);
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
                    Topology = PrimitiveTopology.TriangleList,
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
                };

                PipelineMultisampleStateCreateInfo multisample = new()
                {
                    SType = StructureType.PipelineMultisampleStateCreateInfo,
                    RasterizationSamples = SampleCountFlags.Count1Bit,
                };

                PipelineColorBlendAttachmentState blendAttachment = new()
                {
                    ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit
                                   | ColorComponentFlags.BBit | ColorComponentFlags.ABit,
                };

                PipelineColorBlendStateCreateInfo blend = new()
                {
                    SType = StructureType.PipelineColorBlendStateCreateInfo,
                    AttachmentCount = 1,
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
                PipelineRenderingCreateInfo rendering = new()
                {
                    SType = StructureType.PipelineRenderingCreateInfo,
                    ColorAttachmentCount = 1,
                    PColorAttachmentFormats = &colorFormat,
                };

                GraphicsPipelineCreateInfo pipelineInfo = new()
                {
                    SType = StructureType.GraphicsPipelineCreateInfo,
                    PNext = &rendering,
                    StageCount = 2,
                    PStages = stages,
                    PVertexInputState = &vertexInput,
                    PInputAssemblyState = &inputAssembly,
                    PViewportState = &viewport,
                    PRasterizationState = &rasterization,
                    PMultisampleState = &multisample,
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
            vk.DestroyShaderModule(ctx.Device, fragment, null);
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
