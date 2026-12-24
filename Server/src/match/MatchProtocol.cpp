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
        WriteToken(out, result.hasToken, result.token);
        return out;
    }

    bool DecodeLoginResult(const std::vector<uint8_t>& payload, LoginResult& result)
    {
        rank::ByteReader reader = Open(payload, MessageType::LoginResult);
        result.status = static_cast<LoginStatus>(reader.ReadByte());
        result.name = ReadString(reader);
        result.rp = reader.ReadUInt32();
        return ReadToken(reader, result.hasToken, result.token) && Complete(reader);
    }

    std::vector<uint8_t> EncodeMatchFound(const MatchFound& found)
    {
        std::vector<uint8_t> out = Encode(MessageType::MatchFound);
        WriteUInt64(out, found.matchId);
        WriteString(out, found.opponentName);
        rank::WriteUInt32(out, found.opponentRp);
        return out;
    }

    bool DecodeMatchFound(const std::vector<uint8_t>& payload, MatchFound& found)
    {
        rank::ByteReader reader = Open(payload, MessageType::MatchFound);
        found.matchId = ReadUInt64(reader);
        found.opponentName = ReadString(reader);
        found.opponentRp = reader.ReadUInt32();
        return Complete(reader);
    }

    std::vector<uint8_t> EncodeMatchEnded(uint64_t matchId)
    {
        std::vector<uint8_t> out = Encode(MessageType::MatchEnded);
        WriteUInt64(out, matchId);
        return out;
    }

    bool DecodeMatchEnded(const std::vector<uint8_t>& payload, uint64_t& matchId)
    {
        rank::ByteReader reader = Open(payload, MessageType::MatchEnded);
        matchId = ReadUInt64(reader);
        return Complete(reader);
    }
}
