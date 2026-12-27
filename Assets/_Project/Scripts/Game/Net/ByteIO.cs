using System;
using System.Collections.Generic;

namespace PokerDefense.Game
{
    // ByteWriter - 정수를 큰 자리 바이트부터 bytes 끝에 덧붙임 (빅엔디언, CPU와 상관없이 같은 바이트)
    // 결과 제출(RunProtocol)과 대전(MatchProtocol)이 함께 씀
    internal static class ByteWriter
    {
        // 2바이트
        public static void WriteUInt16(List<byte> bytes, ushort value)
        {
            bytes.Add((byte)(value >> 8));
            bytes.Add((byte)value);
        }

        // 4바이트
        public static void WriteUInt32(List<byte> bytes, uint value)
        {
            bytes.Add((byte)(value >> 24));
            bytes.Add((byte)(value >> 16));
            bytes.Add((byte)(value >> 8));
            bytes.Add((byte)value);
        }

        // 8바이트
        public static void WriteUInt64(List<byte> bytes, ulong value)
        {
            WriteUInt32(bytes, (uint)(value >> 32));
            WriteUInt32(bytes, (uint)value);
        }
    }

    // ByteReader - 본문을 앞에서부터 차례로 읽음
    // 바이트가 모자라면 실패 상태(Ok = false)가 되고, 그 읽기부터는 모두 0을 돌려줌
    // 그래서 읽는 쪽은 매번 확인하지 않고 마지막에 Ok를 한 번만 확인
    internal sealed class ByteReader
    {
        readonly byte[] data;
        int position;

        public ByteReader(byte[] data)
        {
            this.data = data ?? Array.Empty<byte>();
        }

        public bool Ok { get; private set; } = true;
        public int Remaining => data.Length - position;

        // 1바이트
        public byte ReadByte()
        {
            return Require(1) ? data[position++] : (byte)0;
        }

        // 부호 없는 16비트 정수 = 2바이트, RunResult 필드에 맞춰 int로 돌려줌
        public int ReadUInt16()
        {
            if (Require(2) == false)
            {
                return 0;
            }

            int value = (data[position] << 8) | data[position + 1];
            position += 2;
            return value;
        }

        // 부호 없는 32비트 정수 = 4바이트
        public uint ReadUInt32()
        {
            if (Require(4) == false)
            {
                return 0;
            }

            uint value = ((uint)data[position] << 24) | ((uint)data[position + 1] << 16)
                | ((uint)data[position + 2] << 8) | data[position + 3];
            position += 4;
            return value;
        }

        // 부호 없는 64비트 정수 = 8바이트
        public ulong ReadUInt64()
        {
            ulong high = ReadUInt32();
            return (high << 32) | ReadUInt32();
        }

        // count바이트를 그대로 꺼냄 (runId·문자열용)
        public byte[] ReadBytes(int count)
        {
            byte[] bytes = new byte[count];
            if (Require(count))
            {
                Buffer.BlockCopy(data, position, bytes, 0, count);
                position += count;
            }

            return bytes;
        }

        bool Require(int count)
        {
            if (Ok == false || Remaining < count)
            {
                Ok = false;
                return false;
            }

            return true;
        }
    }
}
