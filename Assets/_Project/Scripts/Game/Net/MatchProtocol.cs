using System;
using System.Collections.Generic;
using System.Text;
using PokerDefense.Poker;

namespace PokerDefense.Game
{
    /**
     * MatchProtocol - 대전 프로토콜 v3 인코딩·디코딩 (연결은 하지 않고 바이트 변환만)
     *
     * C++ 서버의 MatchProtocol.h와 같은 형식
     * (형식을 바꾸면 서버 테스트와 MatchProtocolTests의 고정 바이트열도 같이 고쳐야 함)
     *
     * 프레임([길이 4바이트][본문])과 빅엔디언은 결과 제출(RunProtocol)과 같고, 버전은 따로 셈
     * 본문은 [버전][종류] 뒤에 값을 순서대로 이어 붙임 (문자열은 [길이 1바이트][UTF-8])
     * 보내는 메시지는 Encode만, 받는 메시지는 TryDecode만 있음
     */
    public static class MatchProtocol
    {
        // 프로토콜 형식이 바뀌면 이 값을 올림
        public const byte Version = 3;

        // 본문 최대 크기, 넘으면 연결을 끊음
        public const int MaxPayloadSize = 1024;

        public const int TokenSize = 32;

        // 한 웨이브에 쓰는 카드 - 손패 5장, 한 자리는 한 번만 바꿀 수 있으므로 교체도 최대 5장
        public const int DealSize = 10;

        const int HandSize = 5;
        const byte NoSlot = 0xFF;

        // [보내는 메시지]

        // 종류만 있는 메시지 (QueueLeave, Surrender, Ping)
        public static byte[] Encode(MatchMessageType type)
        {
            return Begin(type).ToArray();
        }

        // token - 처음 접속해 계정이 없으면 null
        public static byte[] EncodeLogin(string ruleset, byte[] token)
        {
            List<byte> bytes = Begin(MatchMessageType.Login);
            byte[] name = Encoding.UTF8.GetBytes(ruleset);
            bytes.Add((byte)name.Length);
            bytes.AddRange(name);
            bytes.Add((byte)(token?.Length ?? 0));
            if (token != null)
            {
                bytes.AddRange(token);
            }

            return bytes.ToArray();
        }

        public static byte[] EncodeQueueJoin(MatchMode mode)
        {
            List<byte> bytes = Begin(MatchMessageType.QueueJoin);
            bytes.Add((byte)mode);
            return bytes.ToArray();
        }

        public static byte[] EncodeHandConfirm(MatchHand hand)
        {
            List<byte> bytes = Begin(MatchMessageType.HandConfirm);
            bytes.Add((byte)hand.Wave);
            bytes.Add((byte)hand.Exchanged.Count);
            foreach (int slot in hand.Exchanged)
            {
                bytes.Add((byte)slot);
            }

            bytes.Add(hand.JokerSlot == MatchHand.NoJoker ? NoSlot : (byte)hand.JokerSlot);
            bytes.Add((byte)hand.Category);
            return bytes.ToArray();
        }

        public static byte[] EncodeBoardAction(MatchAction action)
        {
            List<byte> bytes = Begin(MatchMessageType.BoardAction);
            bytes.Add((byte)action.Wave);
            ByteWriter.WriteUInt16(bytes, (ushort)action.Sequence);
            ByteWriter.WriteUInt16(bytes, (ushort)action.Tick);
            bytes.Add((byte)action.Type);
            bytes.Add((byte)action.From);
            bytes.Add((byte)action.To);
            return bytes.ToArray();
        }

        public static byte[] EncodeReady(int wave)
        {
            List<byte> bytes = Begin(MatchMessageType.Ready);
            bytes.Add((byte)wave);
            return bytes.ToArray();
        }

        public static byte[] EncodeWaveResult(MatchWaveResult result)
        {
            List<byte> bytes = Begin(MatchMessageType.WaveResult);
            bytes.Add((byte)result.Wave);
            ByteWriter.WriteUInt16(bytes, (ushort)Math.Min(ushort.MaxValue, result.Damage));
            ByteWriter.WriteUInt32(bytes, result.CombatMs);
            return bytes.ToArray();
        }

        // slot - 후보 중 고른 자리, 고를 수 있는 카드가 없으면 MatchHouseTurn.NoCard
        public static byte[] EncodeHousePick(int wave, int slot)
        {
            List<byte> bytes = Begin(MatchMessageType.HousePick);
            bytes.Add((byte)wave);
            bytes.Add((byte)slot);
            return bytes.ToArray();
        }

        // receivedActions - 지금까지 받은 OpponentAction 수, 서버가 그 뒤부터 다시 보냄
        public static byte[] EncodeMatchResume(ulong matchId, int receivedActions)
        {
            List<byte> bytes = Begin(MatchMessageType.MatchResume);
            ByteWriter.WriteUInt64(bytes, matchId);
            ByteWriter.WriteUInt16(bytes, (ushort)receivedActions);
            return bytes.ToArray();
        }

        // [받는 메시지]
        // 바이트가 모자라거나 남거나, 모르는 값이 들어 있으면 false

        // 종류를 읽음, 버전이 다르거나 너무 짧으면 false
        public static bool TryReadType(byte[] payload, out MatchMessageType type)
        {
            type = payload.Length >= 2 ? (MatchMessageType)payload[1] : default;
            return payload.Length >= 2 && payload[0] == Version;
        }

        public static bool TryDecodeLoginResult(byte[] payload, out MatchLoginResult result)
        {
            ByteReader reader = Open(payload);
            result = new MatchLoginResult
            {
                Status = (MatchLoginStatus)reader.ReadByte(),
                Name = ReadString(reader),
                Rp = reader.ReadUInt32(),
                Tier = (MatchTier)reader.ReadByte(),
                HouseRp = reader.ReadUInt32(),
                HouseTier = (MatchTier)reader.ReadByte(),
                MatchId = reader.ReadUInt64(),
            };

            int tokenSize = reader.ReadByte();
            result.Token = tokenSize == 0 ? null : reader.ReadBytes(tokenSize);
            return Complete(reader) && result.Status <= MatchLoginStatus.UnsupportedRuleset && result.Tier <= MatchTier.Royal
                && result.HouseTier <= MatchTier.Royal && (tokenSize == 0 || tokenSize == TokenSize);
        }

        public static bool TryDecodeMatchFound(byte[] payload, out MatchFound found)
        {
            ByteReader reader = Open(payload);
            found = new MatchFound
            {
                MatchId = reader.ReadUInt64(),
                Mode = (MatchMode)reader.ReadByte(),
                OpponentName = ReadString(reader),
                OpponentRp = reader.ReadUInt32(),
                OpponentTier = (MatchTier)reader.ReadByte(),
            };
            return Complete(reader) && found.Mode <= MatchMode.HouseRules && found.OpponentTier <= MatchTier.Royal;
        }

        public static bool TryDecodeWaveStart(byte[] payload, out MatchWaveStart start)
        {
            ByteReader reader = Open(payload);
            return TryReadWaveStart(reader, out start) && Complete(reader);
        }

        public static bool TryDecodeHandConfirmed(byte[] payload, out MatchHandConfirmed confirmed)
        {
            ByteReader reader = Open(payload);
            confirmed = new MatchHandConfirmed { Automatic = reader.ReadByte() != 0 };
            return TryReadHand(reader, out confirmed.Hand) && Complete(reader);
        }

        public static bool TryDecodeHandReveal(byte[] payload, out MatchHand hand)
        {
            ByteReader reader = Open(payload);
            return TryReadHand(reader, out hand) && Complete(reader);
        }

        public static bool TryDecodeOpponentAction(byte[] payload, out MatchAction action)
        {
            ByteReader reader = Open(payload);
            action = new MatchAction
            {
                Wave = reader.ReadByte(),
                Sequence = reader.ReadUInt16(),
                Tick = reader.ReadUInt16(),
                Type = (MatchActionType)reader.ReadByte(),
                From = reader.ReadByte(),
                To = reader.ReadByte(),
            };
            return Complete(reader) && action.Type <= MatchActionType.Retire
                && action.From < GridBoard.SlotCount && action.To < GridBoard.SlotCount;
        }

        public static bool TryDecodeCombatStart(byte[] payload, out int wave)
        {
            ByteReader reader = Open(payload);
            wave = reader.ReadByte();
            return Complete(reader);
        }

        public static bool TryDecodeOpponentState(byte[] payload, out MatchOpponentState state)
        {
            ByteReader reader = Open(payload);
            state = new MatchOpponentState
            {
                Life = reader.ReadByte(),
                Confirmed = reader.ReadByte() != 0,
                Ready = reader.ReadByte() != 0,
                Connected = reader.ReadByte() != 0,
                Picked = reader.ReadByte() != 0,
                TotalDamage = reader.ReadUInt32(),
                TotalCombatMs = reader.ReadUInt32(),
            };
            return Complete(reader);
        }

        public static bool TryDecodeMatchResult(byte[] payload, out MatchResult result)
        {
            ByteReader reader = Open(payload);
            result = new MatchResult
            {
                MatchId = reader.ReadUInt64(),
                Outcome = (MatchOutcome)reader.ReadByte(),
                Reason = (MatchEndReason)reader.ReadByte(),
                RpBefore = reader.ReadUInt32(),
                RpAfter = reader.ReadUInt32(),
                TierBefore = (MatchTier)reader.ReadByte(),
                TierAfter = (MatchTier)reader.ReadByte(),
            };
            return Complete(reader) && result.Outcome <= MatchOutcome.Void && result.Reason <= MatchEndReason.LifeLeft
                && result.TierBefore <= MatchTier.Royal && result.TierAfter <= MatchTier.Royal;
        }

        public static bool TryDecodeMatchState(byte[] payload, out MatchState state)
        {
            ByteReader reader = Open(payload);
            state = new MatchState
            {
                MatchId = reader.ReadUInt64(),
                Phase = (MatchPhase)reader.ReadByte(),
                PhaseMs = reader.ReadUInt32(),
                Life = reader.ReadByte(),
                NextSequence = reader.ReadUInt16(),
                Confirmed = reader.ReadByte() != 0,
                Ready = reader.ReadByte() != 0,
                HasResult = reader.ReadByte() != 0,
            };
            bool valid = TryReadWaveStart(reader, out state.Wave) && state.Phase <= MatchPhase.Picking;
            state.Picked = reader.ReadByte() != 0;
            state.Turns = new MatchHouseTurn[reader.ReadByte()];
            for (int i = 0; i < state.Turns.Length; i++)
            {
                MatchHouseTurn turn = new MatchHouseTurn { Card = reader.ReadByte(), OpponentCard = reader.ReadByte(), Random = reader.ReadUInt32() };
                valid &= IsChoice(turn.Card, HouseCard.All.Count) && IsChoice(turn.OpponentCard, HouseCard.All.Count);
                state.Turns[i] = turn;
            }

            return valid && Complete(reader);
        }

        public static bool TryDecodeHouseOffer(byte[] payload, out MatchHouseOffer offer)
        {
            ByteReader reader = Open(payload);
            offer = new MatchHouseOffer { Wave = reader.ReadByte(), PickMs = reader.ReadUInt32(), Cards = new int[HouseCard.OfferSize] };
            bool valid = true;
            for (int i = 0; i < offer.Cards.Length; i++)
            {
                offer.Cards[i] = reader.ReadByte();
                valid &= offer.Cards[i] < HouseCard.All.Count;
            }

            offer.Random = reader.ReadUInt32();
            return valid && Complete(reader);
        }

        public static bool TryDecodeHouseReveal(byte[] payload, out MatchHouseReveal reveal)
        {
            ByteReader reader = Open(payload);
            reveal = new MatchHouseReveal { Wave = reader.ReadByte(), Slot = reader.ReadByte(), OpponentSlot = reader.ReadByte() };
            return Complete(reader) && IsChoice(reveal.Slot, HouseCard.OfferSize) && IsChoice(reveal.OpponentSlot, HouseCard.OfferSize);
        }

        static bool IsChoice(int value, int count) => value < count || value == MatchHouseTurn.NoCard;

        static List<byte> Begin(MatchMessageType type)
        {
            return new List<byte>(64) { Version, (byte)type };
        }

        // 버전과 종류 2바이트는 TryReadType에서 확인했으므로 건너뜀
        static ByteReader Open(byte[] payload)
        {
            ByteReader reader = new ByteReader(payload);
            reader.ReadBytes(2);
            return reader;
        }

        static bool Complete(ByteReader reader)
        {
            return reader.Ok && reader.Remaining == 0;
        }

        static string ReadString(ByteReader reader)
        {
            return Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadByte()));
        }

        static bool TryReadWaveStart(ByteReader reader, out MatchWaveStart start)
        {
            start = new MatchWaveStart
            {
                Wave = reader.ReadByte(),
                PrepareMs = reader.ReadUInt32(),
                BankMs = reader.ReadUInt32(),
                Deal = new Card[DealSize],
            };

            bool valid = true;
            for (int i = 0; i < DealSize; i++)
            {
                // 카드 한 장 = 0~51, (숫자 - 2) × 4 + 무늬
                byte card = reader.ReadByte();
                valid &= card < Deck.FullSize;
                start.Deal[i] = new Card((Rank)(card / 4 + 2), (Suit)(card % 4));
            }

            return valid;
        }

        static bool TryReadHand(ByteReader reader, out MatchHand hand)
        {
            hand = new MatchHand { Wave = reader.ReadByte() };
            int[] exchanged = new int[reader.ReadByte()];
            bool valid = exchanged.Length <= HandSize;
            for (int i = 0; i < exchanged.Length; i++)
            {
                exchanged[i] = reader.ReadByte();
                valid &= exchanged[i] < HandSize;
            }

            byte joker = reader.ReadByte();
            hand.Exchanged = exchanged;
            hand.JokerSlot = joker == NoSlot ? MatchHand.NoJoker : joker;
            hand.Category = (HandCategory)reader.ReadByte();
            return valid && hand.JokerSlot < HandSize && hand.Category <= HandCategory.FiveOfAKind;
        }
    }
}
