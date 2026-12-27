using System;
using System.IO;

namespace PokerDefense.Game
{
    /**
     * MatchAccountFile - 게스트 계정의 토큰을 기기에 보관하는 파일
     *
     * 토큰은 계정의 주인임을 증명하는 32바이트 값, 서버가 한 번만 주므로 잃으면 계정도 잃음
     * 읽고 쓰지 못하면 예외를 그대로 던짐 (IsFileError로 거름)
     *   읽지 못한 것을 "계정 없음"으로 보면 새 계정으로 덮어쓰게 되므로 구별해야 함
     */
    public sealed class MatchAccountFile
    {
        readonly string path;

        public MatchAccountFile(string path)
        {
            this.path = path ?? throw new ArgumentNullException(nameof(path));
        }

        // 저장된 토큰, 아직 계정이 없으면 null
        public byte[] Load()
        {
            if (File.Exists(path) == false)
            {
                return null;
            }

            byte[] token = File.ReadAllBytes(path);
            if (token.Length != MatchProtocol.TokenSize)
            {
                throw new InvalidDataException("계정 파일의 크기가 다름: " + token.Length);
            }

            return token;
        }

        // 임시 파일에 다 쓴 뒤 이름만 바꿔, 쓰다 만 파일이 남지 않게 함
        public void Save(byte[] token)
        {
            string directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory) == false)
            {
                Directory.CreateDirectory(directory);
            }

            string temp = path + ".tmp";
            File.WriteAllBytes(temp, token);
            File.Move(temp, path);
        }

        // 다음 로그인 때 새 계정을 만들도록 치워 둠, 서버 주소가 틀렸던 경우에 되돌릴 수 있게 지우지는 않음
        public void SetAside()
        {
            if (File.Exists(path))
            {
                File.Move(path, path + "." + Guid.NewGuid().ToString("N") + ".old");
            }
        }

        public static bool IsFileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is InvalidDataException;
        }
    }
}
