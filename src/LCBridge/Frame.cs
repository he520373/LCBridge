using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Newtonsoft.Json.Linq;

namespace LCBridge
{
    public static class Frame
    {
        static readonly int[][] SMGL3 = new int[][] {
            new int[]{0,1,2,1,12,1,10,1,8,1,4,1}, new int[]{2,1,12,1},
            new int[]{0,1,2,1,6,1,8,1,10,1}, new int[]{0,1,2,1,6,1,12,1,10,1},
            new int[]{2,1,12,1,4,1,6,1}, new int[]{0,1,12,1,10,1,4,1,6,1},
            new int[]{0,1,12,1,10,1,8,1,4,1,6,1}, new int[]{0,1,2,1,12,1},
            new int[]{0,1,2,1,12,1,10,1,8,1,4,1,6,1}, new int[]{0,1,2,1,12,1,10,1,4,1,6,1}
        };
        static readonly int[][] SMGL2 = new int[][] {
            new int[]{12,2,4,2,2,2,6,2,0,2,10,2}, new int[]{4,2,2,2},
            new int[]{12,2,4,2,8,2,0,2,6,2}, new int[]{12,2,4,2,8,2,2,2,6,2},
            new int[]{4,2,10,2,8,2}, new int[]{12,2,2,2,6,2,10,2,8,2},
            new int[]{12,2,2,2,6,2,0,2,10,2,8,2}, new int[]{12,2,4,2,2,2},
            new int[]{12,2,4,2,2,2,6,2,0,2,10,2,8,2}, new int[]{12,2,4,2,2,2,10,2,8,2}
        };
        static readonly int[][] SMGL1 = new int[][] {
            new int[]{2,4,10,4,4,4,12,4,8,4,0,4}, new int[]{10,4,4,4},
            new int[]{2,4,10,4,6,4,8,4,12,4}, new int[]{2,4,10,4,6,4,4,4,12,4},
            new int[]{10,4,4,4,0,4,6,4}, new int[]{2,4,4,4,10,4,0,4},
            new int[]{2,4,4,4,10,4,8,4,12,4}, new int[]{2,4,10,4,4,4},
            new int[]{2,4,10,4,4,4,12,4,8,4,0,4}, new int[]{2,4,10,4,4,4,12,4,0,4,6,4}
        };
        static readonly int[][] SMGR3 = new int[][] {
            new int[]{10,8,0,8,6,8,8,8,4,8,12,8}, new int[]{0,8,6,8},
            new int[]{10,8,0,8,2,8,4,8,8,8}, new int[]{10,8,0,8,2,8,6,8,8,8},
            new int[]{0,8,6,8,12,8,2,8}, new int[]{10,8,6,8,8,8,12,8,2,8},
            new int[]{10,8,6,8,8,8,0,8,4,8,12,8}, new int[]{10,8,0,8,6,8},
            new int[]{10,8,0,8,6,8,8,8,4,8,12,8}, new int[]{10,8,0,8,6,8,12,8,2,8}
        };
        static readonly int[][] SMGR2 = new int[][] {
            new int[]{4,16,2,16,12,16,8,16,10,16,0,16}, new int[]{2,16,12,16},
            new int[]{4,16,2,16,8,16,0,16}, new int[]{4,16,2,16,8,16,10,16,0,16},
            new int[]{2,16,10,16,8,16}, new int[]{4,16,2,16,6,16,10,16,8,16},
            new int[]{4,16,2,16,6,16,12,16,10,16,8,16}, new int[]{4,16,2,16,12,16},
            new int[]{4,16,2,16,12,16,8,16,10,16,0,16}, new int[]{4,16,2,16,12,16,10,16,0,16}
        };
        static readonly int[][] SMGR1 = new int[][] {
            new int[]{8,32,10,32,2,32,4,32,0,32,12,32}, new int[]{10,32,2,32},
            new int[]{8,32,10,32,6,32,0,32,4,32}, new int[]{8,32,10,32,6,32,2,32,4,32},
            new int[]{10,32,2,32,6,32}, new int[]{8,32,10,32,2,32,4,32,0,32},
            new int[]{8,32,10,32,2,32,6,32,0,32,4,32}, new int[]{8,32,10,32,2,32},
            new int[]{8,32,10,32,2,32,4,32,0,32,12,32}, new int[]{8,32,10,32,2,32,12,32,0,32}
        };
        static readonly int[] TM = new int[] { 95, 80, 61, 121, 114, 107, 111, 81, 127, 123, 128, 0, 0, 0, 47 };

        static int tm1721Char(int c) { return (c >= 0 && c < TM.Length) ? TM[c] : 0; }
        static int tranNum(int n) { int v = tm1721Char(n); return ((v >> 4) & 0x0f) | ((v << 4) & 0xf0); }
        static void blankLeadingZeros(int[] d, int s, int e) { for (int i = s; i < e; i++) { if (d[i] != 0) break; d[i] = 10; } }
        static int[] split3(int v) { int n = Math.Max(0, v); return new int[] { (n / 100) % 10, (n / 10) % 10, n % 10 }; }
        static int[] split4(int v) { int n = Math.Max(0, v); return new int[] { (n / 1000) % 10, (n / 100) % 10, (n / 10) % 10, n % 10 }; }
        static void applySegs(int[] buf, int[] segs) { for (int i = 0; i + 1 < segs.Length; i += 2) buf[segs[i]] |= segs[i + 1]; }
        static void paintDigit(int[] buf, int[][] table, int num) { int d = ((num % 10) + 10) % 10; applySegs(buf, table[d]); }
        static void paintPercentBar(int[] buf, int number, bool left)
        {
            if (left)
            {
                if (number >= 1) buf[6] |= 64; if (number >= 2) buf[8] |= 64; if (number >= 3) buf[10] |= 64; if (number >= 4) buf[12] |= 64;
                if (number >= 5) buf[1] |= 1; if (number >= 6) buf[5] |= 1; if (number >= 7) buf[3] |= 1; if (number >= 8) buf[2] |= 64; if (number >= 9) buf[4] |= 64; if (number >= 10) buf[0] |= 64;
            }
            else
            {
                if (number >= 1) buf[9] |= 1; if (number >= 2) buf[11] |= 1; if (number >= 3) buf[0] |= 128; if (number >= 4) buf[2] |= 128; if (number >= 5) buf[4] |= 128;
                if (number >= 6) buf[7] |= 1; if (number >= 7) buf[12] |= 128; if (number >= 8) buf[10] |= 128; if (number >= 9) buf[8] |= 128; if (number >= 10) buf[6] |= 128;
            }
        }
        static void applyLcdSymbols(int[] buf) { buf[0] |= 0x08; buf[1] |= 0x08; buf[3] |= 0x08; buf[4] |= 0x08; buf[6] |= 0x8d; buf[8] |= 0x80; buf[10] |= 0x80; }

        static int[] buildLcdBufShow1(int[] b)
        {
            int[] buf = new int[16];
            buf[0] = tranNum(b[3]); buf[1] = tranNum(b[2]); buf[2] = tranNum(b[1]); buf[3] = tranNum(b[0]);
            buf[4] = tranNum(b[7]); buf[5] = tranNum(b[6]);
            if (b[5] != 0) buf[6] = 0x02;
            buf[6] |= tm1721Char(b[11]) & 0xf0;
            buf[7] |= tm1721Char(b[11]) & 0x0f;
            buf[7] |= (tranNum(b[10]) << 4) & 0xf0;
            buf[8] |= (tranNum(b[10]) >> 4) & 0x0f;
            if (b[9] != 0) buf[7] |= 0x80; else buf[7] &= ~0x80;
            buf[8] |= tm1721Char(b[15]) & 0xf0;
            buf[9] |= tm1721Char(b[15]) & 0x0f;
            buf[9] |= tm1721Char(b[14]) & 0xf0;
            buf[10] |= tm1721Char(b[14]) & 0x0f;
            buf[10] |= tm1721Char(b[13]) & 0xf0;
            buf[11] |= tm1721Char(b[13]) & 0x0f;
            if (b[12] != 0) buf[9] |= 0x80;
            applyLcdSymbols(buf);
            return buf;
        }

        static int[] buildLedBufShow4(int cpuTempC, int cpuTempF, int cpuUtil, int gpuTempC, int gpuTempF, int gpuUtil, int nowShowMode, int showMode)
        {
            int[] buf = new int[16];
            int number = 0;
            if (nowShowMode == 0) { buf[1] |= 4; number = cpuTempC; buf[5] |= 2; }
            else if (nowShowMode == 1) { buf[1] |= 4; number = cpuTempF; buf[3] |= 2; }
            else { buf[1] |= 4; buf[5] |= 4; buf[3] |= 4; number = cpuUtil; buf[1] |= 2; }
            number = Math.Min(999, Math.Max(0, number));
            if (number >= 100) paintDigit(buf, SMGL3, (number / 100) % 10);
            if (number >= 10) paintDigit(buf, SMGL2, (number / 10) % 10);
            if (number >= 0) paintDigit(buf, SMGL1, number % 10);
            int barSrc = number;
            if (showMode == 0) barSrc = cpuTempC;
            if (nowShowMode != 2) barSrc = cpuTempC;
            paintPercentBar(buf, (int)Math.Ceiling(barSrc / 10.0), true);

            if (nowShowMode == 0) { buf[11] |= 4; number = gpuTempC; buf[7] |= 2; }
            else if (nowShowMode == 1) { buf[11] |= 4; number = gpuTempF; buf[9] |= 2; }
            else { buf[11] |= 4; buf[9] |= 4; buf[7] |= 4; number = gpuUtil; buf[11] |= 2; }
            number = Math.Min(999, Math.Max(0, number));
            if (number >= 100) paintDigit(buf, SMGR3, (number / 100) % 10);
            if (number >= 10) paintDigit(buf, SMGR2, (number / 10) % 10);
            if (number >= 0) paintDigit(buf, SMGR1, number % 10);
            barSrc = number;
            if (showMode == 0) barSrc = gpuTempC;
            if (nowShowMode != 2) barSrc = gpuTempC;
            paintPercentBar(buf, (int)Math.Ceiling(barSrc / 10.0), false);
            return buf;
        }

        public static byte[] BuildReport(int seq, int cpuTemp, int cpuUtil, int memUtil, int cpuFreq, int gpuTemp, int gpuUtil, int nowShowMode, int showMode)
        {
            int[] send = new int[64];
            send[0] = seq & 0xff;
            send[2] = 2;
            int v0 = Math.Max(0, cpuTemp);
            int v1 = Math.Max(0, cpuUtil);
            int v2 = Math.Max(0, memUtil);
            int v3 = Math.Max(0, cpuFreq);
            int ii = 4;
            send[ii++] = 0; send[ii++] = (v0 / 100) % 10; send[ii++] = (v0 / 10) % 10; send[ii++] = v0 % 10;
            send[ii++] = 0; send[ii++] = (v1 / 100) % 10; send[ii++] = (v1 / 10) % 10; send[ii++] = v1 % 10;
            send[ii++] = 0; send[ii++] = (v2 / 100) % 10; send[ii++] = (v2 / 10) % 10; send[ii++] = v2 % 10;
            send[ii++] = (v3 / 1000) % 10; send[ii++] = (v3 / 100) % 10; send[ii++] = (v3 / 10) % 10; send[ii++] = v3 % 10;
            ii = 24;
            int[] freqDigits = split4(v3);
            send[ii++] = freqDigits[0]; send[ii++] = freqDigits[1]; send[ii++] = freqDigits[2]; send[ii++] = freqDigits[3];
            blankLeadingZeros(send, 24, 27);
            send[ii++] = 0;
            int[] memDigits = split3(v2);
            send[ii++] = memDigits[0]; send[ii++] = memDigits[1]; send[ii++] = memDigits[2];
            if (send[29] == 0 && send[30] == 0) send[30] = 10;
            send[ii++] = 0;
            int[] cpuUtilDigits = split3(v1);
            send[ii++] = cpuUtilDigits[0]; send[ii++] = cpuUtilDigits[1]; send[ii++] = cpuUtilDigits[2];
            if (send[33] == 0 && send[34] == 0) send[34] = 10;
            send[ii++] = 1;
            int[] tempDigits = split3(v0);
            send[ii++] = tempDigits[0]; send[ii++] = tempDigits[1]; send[ii++] = tempDigits[2];
            if (send[37] == 0) send[37] = 10;
            if (v0 >= 1000)
            {
                send[37] = (v0 / 1000) % 10; send[38] = (v0 / 100) % 10; send[39] = (v0 / 10) % 10;
                send[36] = 0;
            }
            int[] lcdIn = new int[16];
            for (int k = 0; k < 16; k++) lcdIn[k] = send[24 + k];
            int[] lcdBuf = buildLcdBufShow1(lcdIn);
            for (int k = 0; k < 16; k++) send[24 + k] = lcdBuf[k] & 0xff;

            int cpuTempF = (int)Math.Floor(cpuTemp * 9.0 / 5.0 + 32);
            int gpuTempF = (int)Math.Floor(gpuTemp * 9.0 / 5.0 + 32);
            int[] ledBuf = buildLedBufShow4(cpuTemp, cpuTempF, cpuUtil, gpuTemp, gpuTempF, gpuUtil, nowShowMode, showMode);
            for (int k = 0; k < 16; k++) send[40 + k] = ledBuf[k] & 0xff;

            byte[] res = new byte[64];
            for (int k = 0; k < 64; k++) res[k] = (byte)(send[k] & 0xff);
            return res;
        }
    }
}
