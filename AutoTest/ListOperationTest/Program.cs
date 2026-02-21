using System;
using System.Collections.ObjectModel;
using System.Linq;
using serial_scope_wpf.Models;

namespace ListOperationTest
{
    class Program
    {
        static void Main(string[] args)
        {
            DebugLog.WriteLine("列表操作功能测试");
            DebugLog.WriteLine("==================");

            // 创建测试数据
            var sendItems = new ObservableCollection<SendItem>
            {
                new SendItem { Index = 1, Data = "AA BB CC", Type = SendType.HEX, IsSelected = false },
                new SendItem { Index = 2, Data = "DD EE FF", Type = SendType.HEX, IsSelected = true },
                new SendItem { Index = 3, Data = "11 22 33", Type = SendType.HEX, IsSelected = true },
                new SendItem { Index = 4, Data = "44 55 66", Type = SendType.HEX, IsSelected = false },
                new SendItem { Index = 5, Data = "77 88 99", Type = SendType.HEX, IsSelected = true }
            };

            DebugLog.WriteLine("初始列表:");
            PrintItems(sendItems);

            // 测试MoveUp
            DebugLog.WriteLine("\n执行MoveUp (选中项上移):");
            MoveUp(sendItems);
            PrintItems(sendItems);

            // 测试MoveDown
            DebugLog.WriteLine("\n执行MoveDown (选中项下移):");
            MoveDown(sendItems);
            PrintItems(sendItems);

            // 测试DeleteSelected
            DebugLog.WriteLine("\n执行DeleteSelected (删除选中项):");
            DeleteSelected(sendItems);
            PrintItems(sendItems);

            // 测试ClearList
            DebugLog.WriteLine("\n执行ClearList (清空列表):");
            ClearList(sendItems);
            PrintItems(sendItems);

            DebugLog.WriteLine("\n测试完成");
        }

        static void MoveUp(ObservableCollection<SendItem> items)
        {
            var selectedItems = items.Where(item => item.IsSelected).OrderBy(item => items.IndexOf(item)).ToList();
            foreach (var item in selectedItems)
            {
                int index = items.IndexOf(item);
                if (index > 0)
                {
                    items.Move(index, index - 1);
                }
            }
            RenumberItems(items);
        }

        static void MoveDown(ObservableCollection<SendItem> items)
        {
            var selectedItems = items.Where(item => item.IsSelected).OrderByDescending(item => items.IndexOf(item)).ToList();
            foreach (var item in selectedItems)
            {
                int index = items.IndexOf(item);
                if (index < items.Count - 1)
                {
                    items.Move(index, index + 1);
                }
            }
            RenumberItems(items);
        }

        static void DeleteSelected(ObservableCollection<SendItem> items)
        {
            var selectedItems = items.Where(item => item.IsSelected).ToList();
            foreach (var item in selectedItems)
            {
                items.Remove(item);
            }
            RenumberItems(items);
        }

        static void ClearList(ObservableCollection<SendItem> items)
        {
            items.Clear();
        }

        static void RenumberItems(ObservableCollection<SendItem> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                items[i].Index = i + 1;
            }
        }

        static void PrintItems(ObservableCollection<SendItem> items)
        {
            if (items.Count == 0)
            {
                DebugLog.WriteLine("  (空列表)");
                return;
            }

            foreach (var item in items)
            {
                string selectedMark = item.IsSelected ? " ✓" : "  ";
                DebugLog.WriteLine($"  {item.Index}.{selectedMark} {item.Data} ({item.TypeText})");
            }
        }
    }
}