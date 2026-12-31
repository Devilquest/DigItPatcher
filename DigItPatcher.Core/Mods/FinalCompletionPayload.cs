namespace DigItPatcher.Core.Mods;

/// <summary>Assembled segment 2 payload, its added NE relocations, and the map signpost hook target.</summary>
internal readonly record struct FinalCompletionBuild(
    byte[] Payload,
    IReadOnlyList<NeRelocation> Relocations,
    ushort MapSignHookAddress);

/// <summary>Assembles the 16-bit x86 segment 2 extension for the Final Completion mod.</summary>
internal static class FinalCompletionPayload
{
    internal const ushort Seg2OriginalLength = 0x3FA4;
    internal const int Seg2OriginalRelocationCount = 613;

    // Hook sites in seg2 (seg2:0x1C59, seg2:0x0C26) and jump targets (seg2:0x1C71, seg2:0x206C, seg2:0x0C2B/0x0C37/0x0CAF).
    internal const ushort Slide1HookOffset = 0x1C59;
    internal static readonly byte[] Slide1HookOriginal = [0x3D, 0x00, 0x00, 0x75, 0x13];
    private const ushort Case1Offset = 0x1C71;
    private const ushort PostFadeOutOffset = 0x206C;

    internal const ushort MapSignHookOffset = 0x0C26;
    internal static readonly byte[] MapSignHookOriginal = [0x6B, 0x06, 0x8A, 0x78, 0x14];
    private const ushort MapSignContinueOffset = 0x0C2B;
    private const ushort MapSignDrawOffset = 0x0C37;
    private const ushort MapSignSkipOffset = 0x0CAF;

    // DGROUP offsets (DS:0x11B2, DS:0x11B6, DS:0x1294, DS:0x1296, DS:0x141E, DS:0x0BC6, DS:0x765C, DS:0x775C, DS:0x7A9A, DS:0x7A9C, DS:0xC95C, DS:0xD0C8).
    private const ushort DsDigitCfgPtr = 0x11B2;
    private const ushort DsTotalLevels = 0x11B6;
    private const ushort DsActiveSlot = 0x1294;
    private const ushort DsGameState = 0x1296;
    private const ushort DsBossWord = 0x141E;
    private const ushort DsDefaultRamp = 0x0BC6;
    private const ushort DsGlyphWidth = 0x765C;
    private const ushort DsGlyphHeight = 0x775C;
    private const ushort DsPageSel1D = 0x7A9A;
    private const ushort DsPageSel1E = 0x7A9C;
    private const ushort DsMasterPal = 0xC95C;
    private const ushort DsActiveRamp = 0xD0C8;

    // Internal seg2 far-callable routines (seg2:0x0002, seg2:0x002E, seg2:0x00CE, seg2:0x13FF, seg2:0x256E, seg2:0x27E2, seg2:0x2805, seg2:0x1940).
    private const ushort FnCountCompleted = 0x0002;
    private const ushort FnGetPercent = 0x002E;
    private const ushort FnWriteCfg = 0x00CE;
    private const ushort FnClearInput = 0x13FF;
    private const ushort FnPollInput = 0x256E;
    private const ushort FnResetTimer = 0x27E2;
    private const ushort FnReadTimer = 0x2805;
    private const ushort StrPhase1 = 0x1940;

    // External far-call targets (seg3:0x0047, seg3:0x047E, seg4:0x01C3, seg4:0x039A, seg4:0x03C2).
    private const ushort ExtGetKeySeg = 3, ExtGetKeyOff = 0x0047;
    private const ushort ExtDrawCenteredSeg = 3, ExtDrawCenteredOff = 0x047E;
    private const ushort ExtBlitPageSeg = 4, ExtBlitPageOff = 0x01C3;
    private const ushort ExtFadeInSeg = 4, ExtFadeInOff = 0x039A;
    private const ushort ExtFadeOutSeg = 4, ExtFadeOutOff = 0x03C2;

    // Free palette ranges in Frame 0 (81..105, 167..190) and background index 15.
    private const byte PalBlk1Start = 81;
    private const ushort PalBlk1Bytes = 25 * 3;
    private const byte PalBlk2Start = 167;
    private const ushort PalBlk2Count = 24;
    private const ushort PalBlk2Bytes = PalBlk2Count * 3;
    private const byte IdxWhite = 81;
    private const byte IdxGreen = 93;
    private const byte IdxOutline = 105;
    private const byte IdxGray = 167;
    private const byte IdxGold = 179;
    private const byte IdxBg = 15;

    internal const ushort Phase1Ticks = 1500;
    internal const ushort Phase2Ticks = 1410;

    // Stack locals for slide1_proc (`enter 0x1A0, 0`).
    private const ushort FrameSize = 0x1A0;
    private const sbyte LocCompleted = -0x02;
    private const sbyte LocPercent = -0x04;
    private const sbyte LocTotal = -0x06;
    private const sbyte LocBg = -0x0A;
    private const sbyte LocStep = -0x0C;
    private const short LocPctStr = -0x02C;
    private const short LocLvlStr = -0x04C;
    private const short LocSaved1 = -0x098;
    private const short LocSaved2 = -0x0E0;
    private const short LocTarget1 = -0x12C;
    private const short LocTarget2 = -0x174;

    private static readonly Lazy<FinalCompletionBuild> Cached = new(() => Build(Phase1Ticks, Phase2Ticks));

    /// <summary>Returns the cached production payload for <c>Final Completion</c>.</summary>
    public static FinalCompletionBuild Default => Cached.Value;

    /// <summary>Assembles the segment 2 extension with the requested phase durations.</summary>
    public static FinalCompletionBuild Build(ushort phase1Ticks, ushort phase2Ticks)
    {
        var a = new Asm16(Seg2OriginalLength);

        EmitTrampolines(a);
        EmitWrappersAndPaletteHelpers(a);
        EmitDrawingHelpers(a);
        EmitTimingAndFormattingHelpers(a);
        EmitScaled2xHelpers(a);
        EmitSlide1Proc(a, phase1Ticks, phase2Ticks);

        a.PascalString("str_final_completion", "Final Completion");
        a.PascalString("str_game_complete", "Game Complete!");
        a.PascalString("str_of", " of ");
        a.PascalString("str_levels", " Levels");

        byte[] payload = a.Resolve();
        return new FinalCompletionBuild(payload, a.Relocations, (ushort)a.Labels["map_sign_hook"]);
    }

    private static void EmitTrampolines(Asm16 a)
    {
        a.Label("entry");
        a.Emit([0x3D, 0x00, 0x00]); // cmp ax, 0
        a.Je("is_slide0");
        a.JmpAbs(Case1Offset);
        a.Label("is_slide0");
        a.Call("slide1_proc");
        a.JmpAbs(PostFadeOutOffset);

        a.Label("map_sign_hook");
        a.Emit([0x83, 0x3E, 0x8A, 0x78, 0x04]); // cmp word [DS:0x788A], 4
        a.Jne("msh_normal");
        a.Emit([0xF7, 0x06]);
        a.U16(DsBossWord);
        a.U16(0x0001);
        a.Jne("msh_draw");
        a.JmpAbs(MapSignSkipOffset);
        a.Label("msh_draw");
        a.JmpAbs(MapSignDrawOffset);
        a.Label("msh_normal");
        a.Emit(MapSignHookOriginal);
        a.JmpAbs(MapSignContinueOffset);
    }

    private static void EmitWrappersAndPaletteHelpers(Asm16 a)
    {
        a.Label("fn_fade_in");
        a.CallFar(ExtFadeInSeg, ExtFadeInOff);
        a.U8(0xC3);

        a.Label("fn_fade_out");
        a.CallFar(ExtFadeOutSeg, ExtFadeOutOff);
        a.U8(0xC3);

        a.Label("fn_get_key");
        a.CallFar(ExtGetKeySeg, ExtGetKeyOff);
        a.U8(0xC3);

        a.Label("wait_vsync");
        a.Emit([0x50, 0x52, 0xBA, 0xDA, 0x03]); // push ax; push dx; mov dx, 0x03DA
        a.Label("wv_in");
        a.Emit([0xEC, 0xA8, 0x08]);
        a.Jne("wv_in");
        a.Label("wv_out");
        a.Emit([0xEC, 0xA8, 0x08]);
        a.Je("wv_out");
        a.Emit([0x5A, 0x58, 0xC3]);

        a.Label("fill_pal_bg");
        a.Emit([0x50, 0x51, 0x57, 0x06, 0x1E, 0x07, 0xFC]);
        a.Label("fpb_loop");
        a.Emit([0x8A, 0x46]); a.I8(LocBg); a.U8(0xAA);
        a.Emit([0x8A, 0x46]); a.I8((sbyte)(LocBg + 1)); a.U8(0xAA);
        a.Emit([0x8A, 0x46]); a.I8((sbyte)(LocBg + 2)); a.U8(0xAA);
        a.Loop("fpb_loop");
        a.Emit([0x07, 0x5F, 0x59, 0x58, 0xC3]);

        a.Label("fn_blit_page");
        a.Emit([0x50, 0x52]);
        a.CallFar(ExtBlitPageSeg, ExtBlitPageOff);
        a.U8(0xC3);

        a.Label("fn_draw_centered");
        a.Emit([0x50, 0x52, 0x53, 0x56]);
        a.CallFar(ExtDrawCenteredSeg, ExtDrawCenteredOff);
        a.U8(0xC3);
    }

    private static void EmitDrawingHelpers(Asm16 a)
    {
        a.Label("draw_outlined_1x");
        a.U8(0x60);
        a.Emit([0x50, 0x51, 0x52, 0xB0, IdxOutline]);
        a.Call("set_flat_ramp");
        a.Emit([0x5A, 0x59, 0x58]);
        (int Dx, int Dy)[] offsets = [(-1, 0), (1, 0), (0, -1), (0, 1)];
        foreach (var (dx, dy) in offsets)
        {
            a.U8(0x60);
            if (dx == -1) a.U8(0x48);
            else if (dx == 1) a.U8(0x40);
            if (dy == -1) a.U8(0x4A);
            else if (dy == 1) a.U8(0x42);
            a.Call("fn_draw_centered");
            a.U8(0x61);
        }

        a.U8(0x60);
        a.Emit([0x88, 0xC8, 0x88, 0xEC]); // mov al, cl; mov ah, ch
        a.Call("set_linear_ramp");
        a.U8(0x61);
        a.Call("fn_draw_centered");
        a.U8(0x61);
        a.U8(0xC3);

        a.Label("set_flat_ramp");
        a.Emit([0x06, 0x1E, 0x07, 0xBF]);
        a.U16(DsActiveRamp);
        a.Emit([0xFC, 0xC6, 0x05, 0x00, 0x47, 0xB9, 0x0C, 0x00, 0xF3, 0xAA, 0x30, 0xC0, 0xAA, 0xAA, 0xAA, 0x07, 0xC3]);

        a.Label("set_linear_ramp");
        a.Emit([0x06, 0x1E, 0x07, 0xBF]);
        a.U16(DsActiveRamp);
        a.Emit([0xFC, 0xC6, 0x05, 0x00, 0x47, 0x84, 0xE4]);
        a.Je("slr_normal");
        a.Emit([0xAA, 0xB9, 0x0B, 0x00]);
        a.Jmp("slr_loop");
        a.Label("slr_normal");
        a.Emit([0xB9, 0x0C, 0x00]);
        a.Label("slr_loop");
        a.Emit([0xAA, 0xFE, 0xC0]);
        a.Loop("slr_loop");
        a.Emit([0x30, 0xC0, 0xAA, 0xAA, 0xAA, 0x07, 0xC3]);
    }

    private static void EmitTimingAndFormattingHelpers(Asm16 a)
    {
        a.Label("wait_phase");
        a.Emit([0x56, 0x89, 0xC6]);
        a.CallSeg2Far(FnPollInput);
        a.Emit([0x6A, 0x00, 0x6A, 0x00]);
        a.CallSeg2Far(FnResetTimer);
        a.Emit([0x6A, 0x02, 0x6A, 0x00]);
        a.CallSeg2Far(FnResetTimer);
        a.Label("wp_loop");
        a.Emit([0x6A, 0x02]);
        a.CallSeg2Far(FnReadTimer);
        a.Emit([0x3D, 0x06, 0x00]);
        a.Jbe("wp_check_timeout");
        a.CallSeg2Far(FnPollInput);
        a.Emit([0x6A, 0x02, 0x6A, 0x00]);
        a.CallSeg2Far(FnResetTimer);
        a.Label("wp_check_timeout");
        a.Emit([0x6A, 0x00]);
        a.CallSeg2Far(FnReadTimer);
        a.Emit([0x39, 0xF0]);
        a.Jae("wp_done");
        a.Call("fn_get_key");
        a.Emit([0x09, 0xC0]);
        a.Jl("wp_loop");
        a.Label("wp_done");
        a.Emit([0x5E, 0xC3]);

        a.Label("write_dac_lerp");
        a.Emit([0x60, 0xBA, 0xC8, 0x03, 0xEE, 0x42, 0x31, 0xFF]);
        a.Label("wdl_loop");
        a.Emit([0x36, 0x8A, 0x04, 0x46, 0x30, 0xE4, 0x52, 0x51, 0x36, 0x8A, 0x93]);
        a.I16(LocBg);
        a.Emit([0x30, 0xF6, 0x29, 0xD0, 0x52, 0xF7, 0xEB, 0xC1, 0xF8, 0x05, 0x5A, 0x01, 0xD0, 0x59, 0x5A, 0xEE, 0x47, 0x83, 0xFF, 0x03]);
        a.Jne("wdl_next");
        a.Emit([0x31, 0xFF]);
        a.Label("wdl_next");
        a.Loop("wdl_loop");
        a.Emit([0x61, 0xC3]);

        a.Label("append_u16_decimal");
        a.Emit([0x53, 0x51, 0x52, 0xBB, 0x0A, 0x00, 0x31, 0xC9]);
        a.Label("aud_div");
        a.Emit([0x31, 0xD2, 0xF7, 0xF3, 0x52, 0x41, 0x09, 0xC0]);
        a.Jne("aud_div");
        a.Label("aud_emit");
        a.Emit([0x58, 0x04, 0x30, 0xAA]);
        a.Loop("aud_emit");
        a.Emit([0x5A, 0x59, 0x5B, 0xC3]);
    }

    private static void EmitScaled2xHelpers(Asm16 a)
    {
        a.Label("draw_scaled_2x");
        a.Emit([0xC8, 0x10, 0x00, 0x00, 0x60, 0x06, 0x0F, 0xA0]);
        a.Emit([0x89, 0x46, 0xFE, 0x89, 0x56, 0xFC, 0x36, 0x8A, 0x04, 0x30, 0xE4, 0x89, 0x46, 0xF8, 0x46, 0x89, 0x76, 0xFA]);
        a.Emit([0x8E, 0x26]); a.U16(DsPageSel1E);
        a.Emit([0x8E, 0x06]); a.U16(DsPageSel1D);

        a.Label("ds2_char_loop");
        a.Emit([0x83, 0x7E, 0xF8, 0x00]);
        a.Jne("ds2_has_char");
        a.Jmp("ds2_done");
        a.Label("ds2_has_char");
        a.Emit([0xFF, 0x4E, 0xF8, 0x8B, 0x76, 0xFA, 0x36, 0x8A, 0x04, 0xFF, 0x46, 0xFA, 0x30, 0xE4, 0x89, 0xC3, 0xD1, 0xE3]);
        a.Emit([0x8B, 0x8F]); a.U16(DsGlyphWidth);
        a.Emit([0x89, 0x4E, 0xF6, 0x8B, 0x8F]); a.U16(DsGlyphHeight);
        a.Emit([0x89, 0x4E, 0xF4, 0x31, 0xD2, 0xBB, 0x1A, 0x00, 0xF7, 0xF3, 0x69, 0xC0, 0x00, 0x0F, 0x6B, 0xD2, 0x0C, 0x01, 0xD0, 0x89, 0x46, 0xF2]);
        a.Emit([0x69, 0x46, 0xFC, 0x40, 0x01, 0x03, 0x46, 0xFE, 0x89, 0x46, 0xF0, 0x8B, 0x56, 0xF4, 0x42]);
        a.Label("ds2_row_loop");
        a.Emit([0x8B, 0x76, 0xF2, 0x8B, 0x7E, 0xF0, 0x8B, 0x4E, 0xF6, 0x41]);
        a.Label("ds2_col_loop");
        a.Emit([0x64, 0x8A, 0x04, 0x46, 0x84, 0xC0]);
        a.Je("ds2_skip_px");
        a.Emit([0x25, 0x0F, 0x00, 0x89, 0xC3, 0x8A, 0x87]); a.U16(DsActiveRamp);
        a.Emit([0x26, 0x88, 0x05, 0x26, 0x88, 0x45, 0x01, 0x26, 0x88, 0x85, 0x40, 0x01, 0x26, 0x88, 0x85, 0x41, 0x01]);
        a.Label("ds2_skip_px");
        a.Emit([0x83, 0xC7, 0x02]);
        a.Loop("ds2_col_loop");
        a.Emit([0x81, 0x46, 0xF2, 0x40, 0x01, 0x81, 0x46, 0xF0, 0x80, 0x02, 0x4A]);
        a.Jne("ds2_row_loop");
        a.Emit([0x8B, 0x46, 0xF6, 0x40, 0xD1, 0xE0, 0x01, 0x46, 0xFE]);
        a.Jmp("ds2_char_loop");
        a.Label("ds2_done");
        a.Emit([0x0F, 0xA1, 0x07, 0x61, 0xC9, 0xC3]);

        a.Label("draw_outlined_2x_centered");
        a.Emit([0x60, 0x50, 0x52, 0x56, 0x36, 0x8A, 0x0C, 0x30, 0xED, 0x46, 0x31, 0xD2, 0x09, 0xC9]);
        a.Je("do2c_w_done");
        a.Label("do2c_w_loop");
        a.Emit([0x36, 0x8A, 0x1C, 0x46, 0x30, 0xFF, 0xD1, 0xE3, 0x03, 0x97]); a.U16(DsGlyphWidth);
        a.U8(0x42);
        a.Loop("do2c_w_loop");
        a.Label("do2c_w_done");
        a.Emit([0x5E, 0x5B, 0x58, 0x29, 0xD0, 0x89, 0xDA, 0x50, 0x52, 0xB0, IdxOutline]);
        a.Call("set_flat_ramp");
        a.Emit([0x5A, 0x58]);
        (int Dx, int Dy)[] offsets2x = [(-2, 0), (2, 0), (0, -2), (0, 2)];
        foreach (var (dx, dy) in offsets2x)
        {
            a.Emit([0x50, 0x52]);
            if (dx == -2) a.Emit([0x48, 0x48]);
            else if (dx == 2) a.Emit([0x40, 0x40]);
            if (dy == -2) a.Emit([0x4A, 0x4A]);
            else if (dy == 2) a.Emit([0x42, 0x42]);
            a.Call("draw_scaled_2x");
            a.Emit([0x5A, 0x58]);
        }

        a.Emit([0x50, 0x52, 0xB0, IdxGreen, 0xB4, 0x01]);
        a.Call("set_linear_ramp");
        a.Emit([0x5A, 0x58]);
        a.Call("draw_scaled_2x");
        a.Emit([0x61, 0xC3]);
    }

    private static void EmitSlide1Proc(Asm16 a, ushort phase1Ticks, ushort phase2Ticks)
    {
        a.Label("slide1_proc");
        a.U8(0xC8); a.U16(FrameSize); a.U8(0x00);
        a.Emit([0x60, 0x06]);

        // Record boss completion bit and auto-save to Underworld node 8 (World=3, SubLevel=0, Node=8).
        a.Emit([0x83, 0x0E]); a.U16(DsBossWord); a.U8(0x01);
        a.U8(0xA1); a.U16(DsActiveSlot);
        a.Emit([0x83, 0xF8, 0x02]);
        a.Ja("skip_autosave");
        a.Emit([0x69, 0xC0, 0xAA, 0x01, 0xC4, 0x3E]); a.U16(DsDigitCfgPtr);
        a.Emit([0x01, 0xC7, 0x83, 0xC7, 0x0E, 0x57, 0xBE]); a.U16(DsGameState);
        a.Emit([0xB9, 0xAA, 0x01, 0xFC, 0xF3, 0xA4, 0x5F]);
        a.Emit([0x26, 0xC7, 0x45, 0x08, 0x03, 0x00]);
        a.Emit([0x26, 0xC7, 0x45, 0x0A, 0x00, 0x00]);
        a.Emit([0x26, 0xC7, 0x45, 0x0C, 0x08, 0x00]);
        a.CallSeg2Far(FnWriteCfg);
        a.Label("skip_autosave");

        a.CallSeg2Far(FnCountCompleted);
        a.Emit([0x89, 0x46]); a.I8(LocCompleted);
        a.CallSeg2Far(FnGetPercent);
        a.Emit([0x89, 0x46]); a.I8(LocPercent);
        a.U8(0xA1); a.U16(DsTotalLevels);
        a.Emit([0x89, 0x46]); a.I8(LocTotal);

        // Save original palette blocks and assemble target ramps on stack.
        a.Emit([0x16, 0x07, 0xFC, 0xBE]); a.U16((ushort)(DsMasterPal + (IdxBg * 3)));
        a.Emit([0x8D, 0xBE]); a.I16(LocBg); a.Emit([0xA4, 0xA4, 0xA4]);

        a.U8(0xBE); a.U16((ushort)(DsMasterPal + (PalBlk1Start * 3)));
        a.Emit([0x8D, 0xBE]); a.I16(LocSaved1);
        a.U8(0xB9); a.U16(PalBlk1Bytes); a.Emit([0xF3, 0xA4]);

        a.U8(0xBE); a.U16((ushort)(DsMasterPal + (PalBlk2Start * 3)));
        a.Emit([0x8D, 0xBE]); a.I16(LocSaved2);
        a.U8(0xB9); a.U16(PalBlk2Bytes); a.Emit([0xF3, 0xA4]);

        a.Emit([0x8D, 0xBE]); a.I16(LocTarget1);
        a.U8(0xBB); a.U16((ushort)(DsDefaultRamp + 1));
        a.Emit([0xB9, 0x0C, 0x00]);
        a.Label("build_white_pal");
        a.Emit([0x8A, 0x07, 0x30, 0xE4, 0x43, 0x6B, 0xF0, 0x03, 0x81, 0xC6]); a.U16(DsMasterPal);
        a.Emit([0xA4, 0xA4, 0xA4]);
        a.Loop("build_white_pal");
        a.U8(0xBE); a.U16((ushort)(DsMasterPal + (144 * 3)));
        a.Emit([0xB9, 0x24, 0x00, 0xF3, 0xA4, 0x30, 0xC0, 0xAA, 0xAA, 0xAA]);

        a.Emit([0x8D, 0xBE]); a.I16(LocTarget2);
        a.U8(0xBE); a.U16((ushort)(DsMasterPal + (132 * 3)));
        a.Emit([0xB9, 0x24, 0x00, 0xF3, 0xA4]);
        a.U8(0xBE); a.U16((ushort)(DsMasterPal + (156 * 3)));
        a.Emit([0xB9, 0x24, 0x00, 0xF3, 0xA4]);

        // First slide stage: fill unused completion palette slots with bg before FadeIn to prevent a flash.
        a.Emit([0x1E, 0x07, 0xFC, 0x8D, 0xB6]); a.I16(LocTarget1);
        a.U8(0xBF); a.U16((ushort)(DsMasterPal + (IdxWhite * 3)));
        a.Emit([0xB9, 0x24, 0x00]);
        a.Label("cp_p1_pal");
        a.Emit([0x36, 0x8A, 0x04, 0x46, 0xAA]);
        a.Loop("cp_p1_pal");

        a.U8(0xBF); a.U16((ushort)(DsMasterPal + (IdxGreen * 3)));
        a.Emit([0xB9, 0x0D, 0x00]);
        a.Call("fill_pal_bg");

        a.U8(0xBF); a.U16((ushort)(DsMasterPal + (PalBlk2Start * 3)));
        a.U8(0xB9); a.U16(PalBlk2Count);
        a.Call("fill_pal_bg");

        a.Emit([0xB0, IdxWhite, 0xB4, 0x00]);
        a.Call("set_linear_ramp");
        a.Emit([0xB8, 0xA0, 0x00, 0xBA, 0xB4, 0x00, 0x8C, 0xCB, 0xBE]); a.U16(StrPhase1);
        a.Call("fn_draw_centered");

        a.Emit([0xB8, 0x1D, 0x00, 0xBA, 0x00, 0x00]);
        a.Call("fn_blit_page");
        a.Call("fn_fade_in");

        a.U8(0xB8); a.U16(phase1Ticks);
        a.Call("wait_phase");
        a.CallSeg2Far(FnClearInput);

        a.Emit([0xC7, 0x46]); a.I8(LocStep); a.Emit([0x20, 0x00]);
        a.Label("fadeout_p1_loop");
        a.Call("wait_vsync");
        a.Emit([0xB0, IdxWhite, 0xB9, 0x24, 0x00, 0x8D, 0xB6]); a.I16(LocTarget1);
        a.Emit([0x8B, 0x5E]); a.I8(LocStep);
        a.Call("write_dac_lerp");
        a.Emit([0x83, 0x7E]); a.I8(LocStep); a.U8(0x00);
        a.Je("fadeout_p1_done");
        a.Emit([0xFF, 0x4E]); a.I8(LocStep);
        a.Jmp("fadeout_p1_loop");
        a.Label("fadeout_p1_done");

        // Second slide stage: draw offscreen onto page 0x1D while DAC for completion indices holds bg.
        a.Emit([0x31, 0xDB, 0xB0, PalBlk1Start, 0xB9]); a.U16(PalBlk1Bytes);
        a.Emit([0x8D, 0xB6]); a.I16(LocTarget1);
        a.Call("write_dac_lerp");
        a.Emit([0xB0, PalBlk2Start, 0xB9]); a.U16(PalBlk2Bytes);
        a.Emit([0x8D, 0xB6]); a.I16(LocTarget2);
        a.Call("write_dac_lerp");

        a.Emit([0xB8, 0x1C, 0x00, 0xBA, 0x1D, 0x00]);
        a.Call("fn_blit_page");

        a.Emit([0x16, 0x07, 0xFC, 0x8D, 0xBE]); a.I16((short)(LocPctStr + 1));
        a.Emit([0x8B, 0x46]); a.I8(LocPercent);
        a.Call("append_u16_decimal");
        a.Emit([0xB0, 0x25, 0xAA, 0x8D, 0xB6]); a.I16((short)(LocPctStr + 1));
        a.Emit([0x89, 0xF8, 0x29, 0xF0, 0x88, 0x46]); a.I8((sbyte)LocPctStr);

        a.Emit([0x8D, 0xBE]); a.I16((short)(LocLvlStr + 1));
        a.Emit([0x8B, 0x46]); a.I8(LocCompleted);
        a.Call("append_u16_decimal");
        a.MovRegLabel(0xBE, "str_of");
        a.Emit([0x2E, 0x8A, 0x0C, 0x30, 0xED, 0x46]);
        a.Label("cp_of");
        a.Emit([0x2E, 0x8A, 0x04, 0x46, 0xAA]);
        a.Loop("cp_of");
        a.Emit([0x8B, 0x46]); a.I8(LocTotal);
        a.Call("append_u16_decimal");
        a.MovRegLabel(0xBE, "str_levels");
        a.Emit([0x2E, 0x8A, 0x0C, 0x30, 0xED, 0x46]);
        a.Label("cp_levels");
        a.Emit([0x2E, 0x8A, 0x04, 0x46, 0xAA]);
        a.Loop("cp_levels");
        a.Emit([0x8D, 0xB6]); a.I16((short)(LocLvlStr + 1));
        a.Emit([0x89, 0xF8, 0x29, 0xF0, 0x88, 0x46]); a.I8((sbyte)LocLvlStr);

        a.Emit([0xB8, 0xA0, 0x00, 0xBA, 0x09, 0x00, 0x8C, 0xCB]);
        a.MovRegLabel(0xBE, "str_final_completion");
        a.Emit([0xB1, IdxWhite, 0xB5, 0x00]);
        a.Call("draw_outlined_1x");

        a.Emit([0xB8, 0xA0, 0x00, 0xBA, 0x17, 0x00, 0x8D, 0xB6]); a.I16(LocPctStr);
        a.Call("draw_outlined_2x_centered");

        a.Emit([0x83, 0x7E]); a.I8(LocPercent); a.U8(0x64);
        a.Jne("draw_below_100");

        a.Emit([0xB8, 0xA0, 0x00, 0xBA, 0xAB, 0x00, 0x8C, 0xCB]);
        a.MovRegLabel(0xBE, "str_game_complete");
        a.Emit([0xB1, IdxGold, 0xB5, 0x01]);
        a.Call("draw_outlined_1x");

        a.Emit([0xB8, 0xA0, 0x00, 0xBA, 0xB9, 0x00, 0x8C, 0xD3, 0x8D, 0xB6]); a.I16(LocLvlStr);
        a.Emit([0xB1, IdxGray, 0xB5, 0x00]);
        a.Call("draw_outlined_1x");
        a.Jmp("p2_blit");

        a.Label("draw_below_100");
        a.Emit([0xB8, 0xA0, 0x00, 0xBA, 0xB4, 0x00, 0x8C, 0xD3, 0x8D, 0xB6]); a.I16(LocLvlStr);
        a.Emit([0xB1, IdxGray, 0xB5, 0x00]);
        a.Call("draw_outlined_1x");

        a.Label("p2_blit");
        a.Call("wait_vsync");
        a.Emit([0xB8, 0x1D, 0x00, 0xBA, 0x00, 0x00]);
        a.Call("fn_blit_page");

        a.Emit([0xC7, 0x46]); a.I8(LocStep); a.Emit([0x00, 0x00]);
        a.Label("fadein_p2_loop");
        a.Call("wait_vsync");
        a.Emit([0x8B, 0x5E]); a.I8(LocStep);
        a.Emit([0xB0, PalBlk1Start, 0xB9]); a.U16(PalBlk1Bytes);
        a.Emit([0x8D, 0xB6]); a.I16(LocTarget1);
        a.Call("write_dac_lerp");
        a.Emit([0xB0, PalBlk2Start, 0xB9]); a.U16(PalBlk2Bytes);
        a.Emit([0x8D, 0xB6]); a.I16(LocTarget2);
        a.Call("write_dac_lerp");
        a.Emit([0x83, 0x7E]); a.I8(LocStep); a.U8(0x20);
        a.Je("fadein_p2_done");
        a.Emit([0xFF, 0x46]); a.I8(LocStep);
        a.Jmp("fadein_p2_loop");
        a.Label("fadein_p2_done");

        // Sync completion colors to DS:0xC95C for FadeOut, then restore original palette while black.
        a.Emit([0x1E, 0x07, 0xFC]);
        EmitStackToDsCopy(a, LocTarget1, (ushort)(DsMasterPal + (PalBlk1Start * 3)), PalBlk1Bytes, "sync_t1");
        EmitStackToDsCopy(a, LocTarget2, (ushort)(DsMasterPal + (PalBlk2Start * 3)), PalBlk2Bytes, "sync_t2");

        a.CallSeg2Far(FnClearInput);
        a.U8(0xB8); a.U16(phase2Ticks);
        a.Call("wait_phase");
        a.Call("fn_fade_out");

        a.Emit([0x1E, 0x07, 0xFC]);
        EmitStackToDsCopy(a, LocSaved1, (ushort)(DsMasterPal + (PalBlk1Start * 3)), PalBlk1Bytes, "rest_s1");
        EmitStackToDsCopy(a, LocSaved2, (ushort)(DsMasterPal + (PalBlk2Start * 3)), PalBlk2Bytes, "rest_s2");

        a.Emit([0x07, 0x61, 0xC9, 0xC3]);
    }

    private static void EmitStackToDsCopy(Asm16 a, short srcLocal, ushort dstDs, ushort byteCount, string loopLabel)
    {
        a.Emit([0x8D, 0xB6]); a.I16(srcLocal);
        a.U8(0xBF); a.U16(dstDs);
        a.U8(0xB9); a.U16(byteCount);
        a.Label(loopLabel);
        a.Emit([0x36, 0x8A, 0x04, 0x46, 0xAA]);
        a.Loop(loopLabel);
    }
}
