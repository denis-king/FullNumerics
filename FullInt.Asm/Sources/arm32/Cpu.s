// =============================================================================
//  ARMv7: int Fullint64KernelsVersion(void): the version of the exported set, as x64/Cpu.asm
// =============================================================================

    .include "abi.inc"

ENTRY Fullint64KernelsVersion
    mov r0, #1
    bx lr
END Fullint64KernelsVersion
