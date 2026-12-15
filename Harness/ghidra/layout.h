/* The layout's structures in ORGCHART.EXE (the 1995 build), as the decompiler is told them by Decomp.java.
   A field named u_XX is not yet understood: XX is its offset in hex. Offsets are in bytes.
   docs/reverse-engineering/program.md#sizing-and-layout describes the routines that use them. */

typedef struct BoxEntry {
    int childGroup;        /* 0x00 the group below the box, or -1 */
    int u_04;
    int u_08;
    int u_0C;
    int box;               /* 0x10 the box's index, or -1 for a silent position */
    int reachRight;        /* 0x14 how far the subtree reaches right of the box's origin */
    int reachLeft;         /* 0x18 how far it reaches left */
    int u_1C;
    int u_20;
    int u_24;
    int u_28;
    int flags2C;           /* 0x2C */
    int left;              /* 0x30 the box's rectangle, in the group */
    int top;               /* 0x34 */
    int right;             /* 0x38 */
    int bottom;            /* 0x3C */
    int u_40;
    int u_44;
    int u_48;
    int u_4C;
    int u_50;
    int u_54;
    int u_58;
    int u_5C;
    int lineX;             /* 0x60 where a line below the box leaves it */
    int u_64;
    int u_68;
    int order;             /* 0x6C */
    int u_70[8];
    int u_90;              /* 0x90 */
    int u_94[12];
    int sideObject[4];     /* 0xC4 an object on each side, or -1 */
    int sideIndex[4];      /* 0xD4 */
    int u_E4;
    int u_E8;
    int width;             /* 0xEC */
    int height;            /* 0xF0 */
    unsigned int flags;    /* 0xF4 0x80: a silent position; byte 0xF5 bit 0: groups below */
} BoxEntry;

typedef struct Group {
    int header;            /* 0x00 class 0x65 << 16 | id */
    int u_04;
    int u_08;
    int u_0C;
    unsigned int flags;    /* 0x10 */
    int stemX;             /* 0x14 */
    int lineY;             /* 0x18 */
    int left;              /* 0x1C the group's rectangle */
    int top;               /* 0x20 */
    int right;             /* 0x24 */
    int bottom;            /* 0x28 */
    int parentEntry;       /* 0x2C -1 for the root */
    int u_30;
    int style;             /* 0x34 the internal layout style */
    int u_38;
    int u_3C;              /* 0x3C */
    int u_40[4];
    int u_50;              /* 0x50 */
    int u_54;
    int firstLineX;        /* 0x58 */
    int lastLineX;         /* 0x5C */
    int u_60[2];
    int u_68;              /* 0x68 */
    int u_6C;
    int gap70;             /* 0x70 */
    int u_74;
    int gap78;             /* 0x78 */
    int u_7C;
    int gap80;             /* 0x80 */
    int gap84;             /* 0x84 */
    int u_88;
    int count;             /* 0x8C boxes in the group */
    int u_90;              /* 0x90 subtracted from the count */
    int contourCount;      /* 0x94 */
    int lineCount;         /* 0x98 */
    int u_9C;
    int linesOffset;       /* 0xA0 the line segments' offset from the block */
    int contourOffset;     /* 0xA4 the contour's offset from the block */
    int u_A8[7];
    int entryOffset[1];    /* 0xC4 each box entry's offset from the block */
} Group;
