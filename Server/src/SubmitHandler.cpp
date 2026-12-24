#include "SubmitHandler.h"

namespace rank
{
    bool HandleSubmit(RankingStore& store, const std::vector<uint8_t>& payload,
        const std::function<void(const std::string&)>& logger, std::vector<uint8_t>& reply)
    {
        RunRecord record;
        if (DecodeSubmit(payload.data(), payload.size(), record) == false)
        {
            // 해석할 수 없는 메시지는 ACK 없이 끊음 (ACK에 넣을 runId부터 믿을 수 없음)
            logger("해석할 수 없는 메시지로 연결 종료");
            return false;
        }

        SubmitAck ack;
        ack.runId = record.runId;
        ack.reason = Validate(record);

        if (ack.reason != RejectReason::None)
        {
            // 값 검사에 걸린 기록은 저장하지 않고 Rejected ACK만 보냄
            ack.status = AckStatus::Rejected;
            ack.total = store.Count();
            logger("거부 " + ToHex(record.runId) + " reason=" + std::to_string(static_cast<int>(ack.reason)));
        }
        else
        {
            RankingStore::Outcome outcome;
            if (store.Submit(record, outcome) == false)
            {
                // 저장에 실패하면 ACK 없이 끊음
                // (ACK를 보내면 클라이언트가 결과 파일을 지워 버림, ACK를 못 받은 클라이언트는 파일을 남겨 두고 다음에 다시 보냄)
                logger("기록 저장 실패로 연결 종료");
                return false;
            }

            ack.status = outcome.status;
            ack.rank = outcome.rank;
            ack.total = outcome.total;
            logger(std::string(outcome.status == AckStatus::Duplicate ? "중복 " : "저장 ") + ToHex(record.runId)
                + " wave=" + std::to_string(record.wave) + " rank=" + std::to_string(ack.rank)
                + "/" + std::to_string(ack.total));
        }

        reply = MakeFrame(EncodeAck(ack));
        return true;
    }
}
