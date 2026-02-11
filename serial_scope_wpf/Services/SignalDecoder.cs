using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 信号解码器实现
    /// </summary>
    public sealed class SignalDecoder : ISignalDecoder
    {
        private readonly Dictionary<string, List<double>> _signalHistory = new();

        /// <summary>从协议帧中提取信号值</summary>
        public Dictionary<string, double> DecodeSignals(ProtocolFrame frame)
        {
            var result = new Dictionary<string, double>();

            foreach (var signal in frame.Signals)
            {
                result[signal.Name] = signal.PhysicalValue;

                // 添加到历史记录
                if (!_signalHistory.ContainsKey(signal.Name))
                {
                    _signalHistory[signal.Name] = new List<double>();
                }

                _signalHistory[signal.Name].Add(signal.PhysicalValue);

                // 限制历史记录长度
                if (_signalHistory[signal.Name].Count > 10000)
                {
                    _signalHistory[signal.Name].RemoveRange(0, 1000);
                }
            }

            return result;
        }

        /// <summary>获取指定信号的历史值</summary>
        public List<double> GetSignalHistory(string signalName, int maxCount = 1000)
        {
            if (_signalHistory.TryGetValue(signalName, out var history))
            {
                var count = Math.Min(maxCount, history.Count);
                return history.GetRange(history.Count - count, count);
            }

            return new List<double>();
        }

        /// <summary>清除信号历史</summary>
        public void ClearHistory()
        {
            _signalHistory.Clear();
        }
    }
}