#include "MatchProtocol.h"

#include "ByteIO.h"

namespace match
{
    namespace
    {
        void WriteUInt64(std::vector<uint8_t>& out, uint64_t value)
        {
            rank::WriteUInt32(out, static_cast<uint32_t>(value >> 32));
            rank::WriteUInt32(out, static_cast<uint32_t>(value));
        }

        uint64_t ReadUInt64(rank::ByteReader& reader)
        {
            uint64_t high = reader.ReadUInt32();
            return (high << 32) | reader.ReadUInt32();
        }

        void WriteString(std::vector<uint8_t>& out, const std::string& text)
        {
            rank::WriteByte(out, static_cast<uint8_t>(text.size()));
            out.insert(out.end(), text.begin(), text.end());
        }

        std::string ReadString(rank::ByteReader& reader)
        {
            std::string text(reader.ReadByte(), '\0');
            if (reader.ReadBytes(reinterpret_cast<uint8_t*>(&text[0]), text.size()) == false)
            {
                text.clear();
            }

            return text;
        }

        void WriteToken(std::vector<uint8_t>& out, bool hasToken, const Token& token)
        {
            rank::WriteByte(out, hasToken ? static_cast<uint8_t>(TokenSize) : 0);
            if (hasToken)
            {
                out.insert(out.end(), token.begin(), token.end());
            }
        }

        bool ReadToken(rank::ByteReader& reader, bool& hasToken, Token& token)
        {
            uint8_t size = reader.ReadByte();
            hasToken = size == TokenSize;
            return size == 0 || (hasToken && reader.ReadBytes(token.data(), token.size()));
        }

        void WriteWaveStart(std::vector<uint8_t>& out, const WaveStart& start)
        {
            rank::WriteByte(out, start.wave);
            rank::WriteUInt32(out, start.prepareMs);
            rank::WriteUInt32(out, start.bankMs);
            out.insert(out.end(), start.deal.begin(), start.deal.end());
        }

        void ReadWaveStart(rank::ByteReader& reader, WaveStart& start)
        {
            start.wave = reader.ReadByte();
            start.prepareMs = reader.ReadUInt32();
            start.bankMs = reader.ReadUInt32();
            reader.ReadBytes(start.deal.data(), start.deal.size());
        }

        void WriteHand(std::vector<uint8_t>& out, const HandMessage& hand)
        {
            rank::WriteByte(out, hand.wave);
            rank::WriteByte(out, static_cast<uint8_t>(hand.play.exchanged.size()));
            out.insert(out.end(), hand.play.exchanged.begin(), hand.play.exchanged.end());
            rank::WriteByte(out, hand.play.joker);
            rank::WriteByte(out, static_cast<uint8_t>(hand.category));
        }

        bool ReadHand(rank::ByteReader& reader, HandMessage& hand)
        {
            hand.wave = reader.ReadByte();
            uint8_t count = reader.ReadByte();
            if (count > HandSize)
            {
                return false;
            }

            hand.play.exchanged.resize(count);
            reader.ReadBytes(hand.play.exchanged.data(), count);
            hand.play.joker = reader.ReadByte();
            hand.category = static_cast<HandCategory>(reader.ReadByte());
            return true;
        }

        void WriteAction(std::vector<uint8_t>& out, const BoardAction& action)
        {
            rank::WriteByte(out, action.wave);
            rank::WriteUInt16(out, action.sequence);
            rank::WriteUInt16(out, action.tick);
            rank::WriteByte(out, static_cast<uint8_t>(action.type));
            rank::WriteByte(out, action.from);
            rank::WriteByte(out, action.to);
        }

        void ReadAction(rank::ByteReader& reader, BoardAction& action)
        {
            action.wave = reader.ReadByte();
            action.sequence = reader.ReadUInt16();
            action.tick = reader.ReadUInt16();
            action.type = static_cast<ActionType>(reader.ReadByte());
            action.from = reader.ReadByte();
            action.to = reader.ReadByte();
        }

        // 종류가 type인지 확인하고, 그 뒤부터 읽는 reader를 돌려줌
        rank::ByteReader Open(const std::vector<uint8_t>& payload, MessageType type)
        {
            MessageType actual;
            bool matches = ReadType(payload, actual) && actual == type;
            return matches ? rank::ByteReader(payload.data() + 2, payload.size() - 2) : rank::ByteReader(nullptr, 0);
        }

        // 모자란 바이트도 남은 바이트도 없어야 올바른 메시지
        bool Complete(const rank::ByteReader& reader)
        {
            return reader.Ok() && reader.Remaining() == 0;
        }
    }

    bool ReadType(const std::vector<uint8_t>& payload, MessageType& type)
    {
        if (payload.size() < 2 || payload[0] != ProtocolVersion)
        {
            return false;
        }

        type = static_cast<MessageType>(payload[1]);
        return true;
    }

    std::vector<uint8_t> Encode(MessageType type)
    {
        return {ProtocolVersion, static_cast<uint8_t>(type)};
    }

    std::vector<uint8_t> EncodeLogin(const Login& login)
    {
        std::vector<uint8_t> out = Encode(MessageType::Login);
        WriteString(out, login.ruleset);
        WriteToken(out, login.hasToken, login.token);
        return out;
    }

    bool DecodeLogin(const std::vector<uint8_t>& payload, Login& login)
    {
        rank::ByteReader reader = Open(payload, MessageType::Login);
        login.ruleset = ReadString(reader);
        return ReadToken(reader, login.hasToken, login.token) && Complete(reader)
            && login.ruleset.empty() == false && login.ruleset.size() <= MaxRulesetLength;
    }

    std::vector<uint8_t> EncodeLoginResult(const LoginResult& result)
    {
        std::vector<uint8_t> out = Encode(MessageType::LoginResult);
        rank::WriteByte(out, static_cast<uint8_t>(result.status));
        WriteString(out, result.name);
        rank::WriteUInt32(out, result.rp);
        rank::WriteByte(out, static_cast<uint8_t>(result.tier));
        WriteUInt64(out, result.matchId);
        WriteToken(out, result.hasToken, result.token);
        return out;
    }

    bool DecodeLoginResult(const std::vector<uint8_t>& payload, LoginResult& result)
    {
        rank::ByteReader reader = Open(payload, MessageType::LoginResult);
        result.status = static_cast<LoginStatus>(reader.ReadByte());
        result.name = ReadString(reader);
        result.rp = reader.ReadUInt32();
        result.tier = static_cast<Tier>(reader.ReadByte());
        result.matchId = ReadUInt64(reader);
        return ReadToken(reader, result.hasToken, result.token) && Complete(reader);
    }

    std::vector<uint8_t> EncodeMatchFound(const MatchFound& found)
    {
        std::vector<uint8_t> out = Encode(MessageType::MatchFound);
        WriteUInt64(out, found.matchId);
        WriteString(out, found.opponentName);
        rank::WriteUInt32(out, found.opponentRp);
        rank::WriteByte(out, static_cast<uint8_t>(found.opponentTier));
        return out;
    }

    bool DecodeMatchFound(const std::vector<uint8_t>& payload, MatchFound& found)
    {
        rank::ByteReader reader = Open(payload, MessageType::MatchFound);
        found.matchId = ReadUInt64(reader);
        found.opponentName = ReadString(reader);
        found.opponentRp = reader.ReadUInt32();
        found.opponentTier = static_cast<Tier>(reader.ReadByte());
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeWaveStart(const WaveStart& start)
    {
        std::vector<uint8_t> out = Encode(MessageType::WaveStart);
        WriteWaveStart(out, start);
        return out;
    }

    bool DecodeWaveStart(const std::vector<uint8_t>& payload, WaveStart& start)
    {
        rank::ByteReader reader = Open(payload, MessageType::WaveStart);
        ReadWaveStart(reader, start);
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeHandConfirm(const HandMessage& hand)
    {
        std::vector<uint8_t> out = Encode(MessageType::HandConfirm);
        WriteHand(out, hand);
        return out;
    }

    bool DecodeHandConfirm(const std::vector<uint8_t>& payload, HandMessage& hand)
    {
        rank::ByteReader reader = Open(payload, MessageType::HandConfirm);
        return ReadHand(reader, hand) && Complete(reader);
    }

    std::vector<uint8_t> EncodeHandConfirmed(const HandConfirmed& confirmed)
    {
        std::vector<uint8_t> out = Encode(MessageType::HandConfirmed);
        rank::WriteByte(out, confirmed.automatic ? 1 : 0);
        WriteHand(out, confirmed.hand);
        return out;
    }

    bool DecodeHandConfirmed(const std::vector<uint8_t>& payload, HandConfirmed& confirmed)
    {
        rank::ByteReader reader = Open(payload, MessageType::HandConfirmed);
        confirmed.automatic = reader.ReadByte() != 0;
        return ReadHand(reader, confirmed.hand) && Complete(reader);
    }

    std::vector<uint8_t> EncodeHandReveal(const HandMessage& hand)
    {
        std::vector<uint8_t> out = Encode(MessageType::HandReveal);
        WriteHand(out, hand);
        return out;
    }

    bool DecodeHandReveal(const std::vector<uint8_t>& payload, HandMessage& hand)
    {
        rank::ByteReader reader = Open(payload, MessageType::HandReveal);
        return ReadHand(reader, hand) && Complete(reader);
    }

    std::vector<uint8_t> EncodeBoardAction(const BoardAction& action)
    {
        std::vector<uint8_t> out = Encode(MessageType::BoardAction);
        WriteAction(out, action);
        return out;
    }

    bool DecodeBoardAction(const std::vector<uint8_t>& payload, BoardAction& action)
    {
        rank::ByteReader reader = Open(payload, MessageType::BoardAction);
        ReadAction(reader, action);
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeOpponentAction(const BoardAction& action)
    {
        std::vector<uint8_t> out = Encode(MessageType::OpponentAction);
        WriteAction(out, action);
        return out;
    }

    bool DecodeOpponentAction(const std::vector<uint8_t>& payload, BoardAction& action)
    {
        rank::ByteReader reader = Open(payload, MessageType::OpponentAction);
        ReadAction(reader, action);
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeReady(uint8_t wave)
    {
        std::vector<uint8_t> out = Encode(MessageType::Ready);
        rank::WriteByte(out, wave);
        return out;
    }

    bool DecodeReady(const std::vector<uint8_t>& payload, uint8_t& wave)
    {
        rank::ByteReader reader = Open(payload, MessageType::Ready);
        wave = reader.ReadByte();
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeCombatStart(uint8_t wave)
    {
        std::vector<uint8_t> out = Encode(MessageType::CombatStart);
        rank::WriteByte(out, wave);
        return out;
    }

    std::vector<uint8_t> EncodeWaveResult(const WaveResult& result)
    {
        std::vector<uint8_t> out = Encode(MessageType::WaveResult);
        rank::WriteByte(out, result.wave);
        rank::WriteUInt16(out, result.damage);
        rank::WriteUInt32(out, result.combatMs);
        return out;
    }

    bool DecodeWaveResult(const std::vector<uint8_t>& payload, WaveResult& result)
    {
        rank::ByteReader reader = Open(payload, MessageType::WaveResult);
        result.wave = reader.ReadByte();
        result.damage = reader.ReadUInt16();
        result.combatMs = reader.ReadUInt32();
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeOpponentState(const OpponentState& state)
    {
        std::vector<uint8_t> out = Encode(MessageType::OpponentState);
        rank::WriteByte(out, state.life);
        rank::WriteByte(out, state.confirmed ? 1 : 0);
        rank::WriteByte(out, state.ready ? 1 : 0);
        rank::WriteByte(out, state.connected ? 1 : 0);
        rank::WriteUInt32(out, state.totalDamage);
        rank::WriteUInt32(out, state.totalCombatMs);
        return out;
    }

    bool DecodeOpponentState(const std::vector<uint8_t>& payload, OpponentState& state)
    {
        rank::ByteReader reader = Open(payload, MessageType::OpponentState);
        state.life = reader.ReadByte();
        state.confirmed = reader.ReadByte() != 0;
        state.ready = reader.ReadByte() != 0;
        state.connected = reader.ReadByte() != 0;
        state.totalDamage = reader.ReadUInt32();
        state.totalCombatMs = reader.ReadUInt32();
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeMatchResult(const MatchResult& result)
    {
        std::vector<uint8_t> out = Encode(MessageType::MatchResult);
        WriteUInt64(out, result.matchId);
        rank::WriteByte(out, static_cast<uint8_t>(result.outcome));
        rank::WriteByte(out, static_cast<uint8_t>(result.reason));
        rank::WriteUInt32(out, result.rpBefore);
        rank::WriteUInt32(out, result.rpAfter);
        rank::WriteByte(out, static_cast<uint8_t>(result.tierBefore));
        rank::WriteByte(out, static_cast<uint8_t>(result.tierAfter));
        return out;
    }

    bool DecodeMatchResult(const std::vector<uint8_t>& payload, MatchResult& result)
    {
        rank::ByteReader reader = Open(payload, MessageType::MatchResult);
        result.matchId = ReadUInt64(reader);
        result.outcome = static_cast<Outcome>(reader.ReadByte());
        result.reason = static_cast<EndReason>(reader.ReadByte());
        result.rpBefore = reader.ReadUInt32();
        result.rpAfter = reader.ReadUInt32();
        result.tierBefore = static_cast<Tier>(reader.ReadByte());
        result.tierAfter = static_cast<Tier>(reader.ReadByte());
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeMatchResume(const MatchResume& resume)
    {
        std::vector<uint8_t> out = Encode(MessageType::MatchResume);
        WriteUInt64(out, resume.matchId);
        rank::WriteUInt16(out, resume.receivedActions);
        return out;
    }

    bool DecodeMatchResume(const std::vector<uint8_t>& payload, MatchResume& resume)
    {
        rank::ByteReader reader = Open(payload, MessageType::MatchResume);
        resume.matchId = ReadUInt64(reader);
        resume.receivedActions = reader.ReadUInt16();
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeMatchState(const MatchState& state)
    {
        std::vector<uint8_t> out = Encode(MessageType::MatchState);
        WriteUInt64(out, state.matchId);
        rank::WriteByte(out, static_cast<uint8_t>(state.phase));
        rank::WriteUInt32(out, state.phaseMs);
        rank::WriteByte(out, state.life);
        rank::WriteUInt16(out, state.nextSequence);
        rank::WriteByte(out, state.confirmed ? 1 : 0);
        rank::WriteByte(out, state.ready ? 1 : 0);
        rank::WriteByte(out, state.hasResult ? 1 : 0);
        WriteWaveStart(out, state.wave);
        return out;
    }

    bool DecodeMatchState(const std::vector<uint8_t>& payload, MatchState& state)
    {
        rank::ByteReader reader = Open(payload, MessageType::MatchState);
        state.matchId = ReadUInt64(reader);
        state.phase = static_cast<MatchPhase>(reader.ReadByte());
        state.phaseMs = reader.ReadUInt32();
        state.life = reader.ReadByte();
        state.nextSequence = reader.ReadUInt16();
        state.confirmed = reader.ReadByte() != 0;
        state.ready = reader.ReadByte() != 0;
        state.hasResult = reader.ReadByte() != 0;
        ReadWaveStart(reader, state.wave);
        return Complete(reader);
    }
}
