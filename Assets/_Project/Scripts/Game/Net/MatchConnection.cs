using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace PokerDefense.Game
{
    /**
     * MatchConnection - 대전 서버와의 TCP 연결 하나
     *
     * 연결, 보내기, 받기는 Worker 스레드에서 하고, 메인 스레드는 큐에 넣고 꺼내기만 하므로 게임이 멈추지 않음
     * 끊기면 다시 쓰지 않고 버림 (다시 접속하는 일은 MatchClient가 새로 만들어서 함)
     * 연결 실패, 끊김, 잘못된 길이는 모두 IsClosed로만 알림
     */
    public sealed class MatchConnection : IDisposable
    {
        readonly Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        readonly ConcurrentQueue<byte[]> received = new ConcurrentQueue<byte[]>();

        readonly object sendLock = new object();  // 아래 셋을 지킴
        readonly List<byte> outgoing = new List<byte>();
        bool connected;
        bool sending;  // 보내는 작업이 돌고 있음 (둘이 동시에 보내면 메시지가 섞임)

        volatile bool closed;

        public MatchConnection(string host, int port)
        {
            // 작은 메시지를 모으지 않고 바로 보냄
            socket.NoDelay = true;
            Task.Run(() => RunAsync(host, port));
        }

        // 받은 메시지를 다 꺼낸 뒤에 처리하려면, TryReceive보다 먼저 읽어 두어야 함
        // (반대로 하면 마지막으로 꺼낸 뒤에 도착한 메시지를 놓칠 수 있음)
        public bool IsClosed => closed;

        // 받은 메시지 하나를 꺼냄 (길이 4바이트를 뺀 본문)
        public bool TryReceive(out byte[] payload) => received.TryDequeue(out payload);

        // 보낼 메시지를 넣음 (아직 연결 중이면 연결된 뒤에 보냄)
        public void Send(byte[] payload)
        {
            lock (sendLock)
            {
                outgoing.AddRange(RunProtocol.Frame(payload));
            }

            StartSending();
        }

        // 기다리던 작업은 소켓이 닫히면서 예외로 끝남
        public void Dispose()
        {
            closed = true;
            socket.Close();
        }

        async Task RunAsync(string host, int port)
        {
            try
            {
                IPAddress address = await RunSubmitter.ResolveAsync(host).ConfigureAwait(false);
                await socket.ConnectAsync(address, port).ConfigureAwait(false);
                lock (sendLock)
                {
                    connected = true;
                }

                StartSending();
                await ReceiveAsync().ConfigureAwait(false);
            }
            catch (Exception error) when (IsDisconnect(error))
            {
            }
            finally
            {
                Dispose();
            }
        }

        async Task ReceiveAsync()
        {
            RunFrameReader reader = new RunFrameReader(MatchProtocol.MaxPayloadSize);
            byte[] buffer = new byte[4096];
            for (;;)
            {
                int count = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), SocketFlags.None)
                    .ConfigureAwait(false);
                // 0이면 서버가 연결을 닫은 것
                if (count == 0)
                {
                    return;
                }

                reader.Append(buffer, count);
                RunFrameReader.Result next;
                while ((next = reader.Next(out byte[] payload)) == RunFrameReader.Result.Frame)
                {
                    received.Enqueue(payload);
                }

                if (next == RunFrameReader.Result.Error)
                {
                    return;
                }
            }
        }

        void StartSending()
        {
            lock (sendLock)
            {
                if (connected == false || sending || outgoing.Count == 0)
                {
                    return;
                }

                sending = true;
            }

            Task.Run(SendAsync);
        }

        // 쌓인 것을 순서대로 다 보낼 때까지 돌고 끝남
        async Task SendAsync()
        {
            try
            {
                for (;;)
                {
                    byte[] bytes;
                    lock (sendLock)
                    {
                        if (outgoing.Count == 0)
                        {
                            sending = false;
                            return;
                        }

                        bytes = outgoing.ToArray();
                        outgoing.Clear();
                    }

                    int sent = 0;
                    while (sent < bytes.Length)
                    {
                        sent += await socket.SendAsync(new ArraySegment<byte>(bytes, sent, bytes.Length - sent),
                            SocketFlags.None).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception error) when (IsDisconnect(error))
            {
                // sending을 켜 둔 채 끝나 더는 보내지 않음, 받는 쪽도 소켓이 닫혀 함께 끝남
                Dispose();
            }
        }

        static bool IsDisconnect(Exception error)
        {
            return error is SocketException || error is ObjectDisposedException || error is OperationCanceledException;
        }
    }
}
