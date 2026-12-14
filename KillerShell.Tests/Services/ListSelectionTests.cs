using System;
using System.Linq;
using System.Threading;
using System.Windows.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>Inverting a selection, on a list that is never shown.</summary>
    public sealed class ListSelectionTests
    {
        [Theory]
        [InlineData("", "abcde")]
        [InlineData("b", "acde")]
        [InlineData("abcd", "e")]
        [InlineData("abcde", "")]
        public void WhatWasPickedIsDroppedAndTheRestIsPicked(string before, string after)
        {
            string picked = OnSta(() =>
            {
                var list = new ListBox { SelectionMode = SelectionMode.Extended, ItemsSource = "abcde".Select(letter => letter.ToString()).ToList() };
                foreach (char letter in before) list.SelectedItems.Add(letter.ToString());

                ListSelection.Invert(list);

                return string.Concat(list.SelectedItems.Cast<string>().OrderBy(letter => letter));
            });

            Assert.Equal(after, picked);
        }

        private static T OnSta<T>(Func<T> work)
        {
            T answer = default!;
            Exception? error = null;
            var thread = new Thread(() => { try { answer = work(); } catch (Exception ex) { error = ex; } });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw new InvalidOperationException("The list failed.", error);
            return answer;
        }
    }
}
