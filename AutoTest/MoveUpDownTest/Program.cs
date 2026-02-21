using System;
using System.Collections.ObjectModel;
using System.Linq;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels;

namespace MoveUpDownTest
{
    class Program
    {
        static void Main(string[] args)
        {
            DebugLog.WriteLine("MoveUp/MoveDown功能测试");

            // 创建测试数据
            var sendFrames = new ObservableCollection<DbcSendFrameViewModel>
            {
                new DbcSendFrameViewModel(new DbcSendFrame { MessageName = "Frame1", IsSelected = false }),
                new DbcSendFrameViewModel(new DbcSendFrame { MessageName = "Frame2", IsSelected = true }),
                new DbcSendFrameViewModel(new DbcSendFrame { MessageName = "Frame3", IsSelected = true }),
                new DbcSendFrameViewModel(new DbcSendFrame { MessageName = "Frame4", IsSelected = false }),
                new DbcSendFrameViewModel(new DbcSendFrame { MessageName = "Frame5", IsSelected = true })
            };

            DebugLog.WriteLine("初始顺序:");
            PrintFrames(sendFrames);

            // 直接测试MoveUp逻辑
            DebugLog.WriteLine("\n执行MoveUp:");
            MoveUp(sendFrames);
            PrintFrames(sendFrames);

            // 再次MoveUp
            DebugLog.WriteLine("\n再次执行MoveUp:");
            MoveUp(sendFrames);
            PrintFrames(sendFrames);

            // 测试MoveDown
            DebugLog.WriteLine("\n执行MoveDown:");
            MoveDown(sendFrames);
            PrintFrames(sendFrames);

            DebugLog.WriteLine("\n测试完成");
        }

        static void MoveUp(ObservableCollection<DbcSendFrameViewModel> frames)
        {
            var selectedFrames = frames.Where(f => f.IsSelected).OrderBy(f => frames.IndexOf(f)).ToList();
            foreach (var frame in selectedFrames)
            {
                int index = frames.IndexOf(frame);
                if (index > 0)
                {
                    frames.Move(index, index - 1);
                }
            }
        }

        static void MoveDown(ObservableCollection<DbcSendFrameViewModel> frames)
        {
            var selectedFrames = frames.Where(f => f.IsSelected).OrderByDescending(f => frames.IndexOf(f)).ToList();
            foreach (var frame in selectedFrames)
            {
                int index = frames.IndexOf(frame);
                if (index < frames.Count - 1)
                {
                    frames.Move(index, index + 1);
                }
            }
        }

        static void PrintFrames(ObservableCollection<DbcSendFrameViewModel> frames)
        {
            for (int i = 0; i < frames.Count; i++)
            {
                DebugLog.WriteLine($"{i}: {frames[i].MessageName} (Selected: {frames[i].IsSelected})");
            }
        }
    }
}