/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/inputPack/aolSearchInput.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/
/***************************************************************************

 File Name:   aolSearchInput.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/

function component (_gadget)
{
    this.autoSuggestHandlerFunc = null;
    this.autoSuggestHandlerContext  = null;
    this.searchHistoryHandlerFunc = null;
    this.searchHistoryHandlerContext = null;
    this.goButtonHandlerFunc = null;
    this.goButtonHandlerContext = null;
    this.criteriaHandlerFunc = null;
    this.criteriaHandlerContext = null;
    this.displayAutoSuggest = false;
    this.g_noFocusText = "";
    this.g_noFocusTextVisible = true;
    this.g_inputField = _gadget.getPartById("inputField");
    this.g_criteriaManager = _gadget.getPartById("searchCriteria");
}
component.prototype.setGoButtonHandler = function(goButtonHandlerContext, goButtonHandlerFunc)
{
    this.goButtonHandlerFunc = goButtonHandlerFunc;
    this.goButtonHandlerContext = goButtonHandlerContext;
    if(this.goButtonHandlerFunc)
    {
        this._gadget.setAttribute("hideGoButton", "false");
    }
    else
    {
        this._gadget.setAttribute("hideGoButton", "true");
    }
}
component.prototype.setAutoSuggestHandler = function(autoSuggestHandlerContext, autoSuggestHandlerFunc)
{
    this.autoSuggestHandlerFunc = autoSuggestHandlerFunc;
    this.autoSuggestHandlerContext  = autoSuggestHandlerContext;
    if(this.searchHistoryHandlerFunc == null)
    {
        this._gadget.setAttribute("useAutoSuggest", "false");
    }
    else
    {
        this._gadget.setAttribute("useAutoSuggest", "true");
    }
}
component.prototype.setSearchHistoryHandler = function(searchHistoryHandlerContext, searchHistoryHandlerFunc)
{
    this.searchHistoryHandlerFunc = searchHistoryHandlerFunc;
    this.searchHistoryHandlerContext = searchHistoryHandlerContext;
    if(this.searchHistoryHandlerFunc == null)
    {
        this._gadget.setAttribute("hideHistoryPopup", "true");
    }
    else
    {
        this._gadget.setAttribute("hideHistoryPopup", "false");
    }
}
component.prototype.setCriteriaHandler = function(criteriaHandlerContext, criteriaHandlerFunc)
{
    this.criteriaHandlerFunc = criteriaHandlerFunc;
    this.criteriaHandlerContext = criteriaHandlerContext;
}
component.prototype.clearText = function()
{
    var inputField = this._gadget.getPartById("inputField");
    inputField.value = "";
    inputField.focus();
}
component.prototype.setSearchCriteriaMenuItems = function(criteriaArray)
{
    this._gadget.removeAllCriteriaItems();
    this._gadget.addCriteriaItemsFromArray(criteriaArray);
}
component.prototype.addCriteriaItem = function(menuItem)
{
    this._gadget.insertCriteriaItemAtIndex(menuItem, this.g_criteriaManager.rowCount);
}
component.prototype.addCriteriaItemsFromArray = function(menuItems)
{
    this._gadget.insertCriteriaItemsAtIndex(menuItems, this.g_criteriaManager.rowCount);
}
component.prototype.insertCriteriaItemAtIndex = function(menuItem, index)
{
    if(menuItem)
    {
        if(index < 0)
        {
            index = 0;
        }
        else if(index > this.g_criteriaManager.rowCount)
        {
            index = this.g_criteriaManager.rowCount;
        }
        if(this._gadget.firstContentChild)
        {
            this._gadget.firstContentChild.parent.insertChildAt(menuItem, index+1);
        }
        else
        {
            this._gadget.addContentChild(menuItem);
        }
        if(menuItem.getAttribute("selected") == "true" || this.g_criteriaManager.selection.rowCount == 0)
        {
            menuItem.command();
        }
    }
}
component.prototype.insertCriteriaItemsAtIndex = function(menuItems, index)
{
    if(menuItems)
    {
        if(index < 0)
        {
            index = 0;
        }
        else if(index > this.g_criteriaManager.rowCount)
        {
            index = this.g_criteriaManager.rowCount;
        }
        var indexToSelect = this.g_criteriaManager.selectedIndex;
        if(this._gadget.firstContentChild)
        {
            var parent = this._gadget.firstContentChild.parent;
            var insertionPoint = index+1;
            for(var i=0; i<menuItems.count; i++)
            {
                var item = menuItems.valueAtIndex(i);
                parent.insertChildAt(item, insertionPoint++);
                if(item.getAttribute("selected") == "true")
                {
                    indexToSelect = i;
                }
            }
        }
        else
        {
            for(var i=0; i<menuItems.count; i++)
            {
                var item = menuItems.valueAtIndex(i);
                this._gadget.addContentChild(item);
                if(item.getAttribute("selected") == "true")
                {
                    indexToSelect = i;
                }
            }
        }
        if(indexToSelect == -1)
        {
            this.g_criteriaManager.getBoxAtRow(0).command();
        }
        else
        {
            this.g_criteriaManager.getBoxAtRow(indexToSelect).command();
        }
    }
}
component.prototype.removeAllCriteriaItems = function()
{
    this.g_criteriaManager.selection.clear();
    this._gadget.deleteContentChildren();
}
component.prototype.removeCriteriaItem = function(menuItem)
{
    if(menuItem)
    {
        var parent = menuItem.parent;
        if(menuItem && parent && parent.gadgetParent == this._gadget.getPartById("criteriaPopup"))
        {
            this._gadget.removeCriteriaItemAtIndex(this.g_criteriaManager.getRowOfBox(menuItem));
        }
    }
}
component.prototype.removeCriteriaItemAtIndex = function(index)
{
    this._gadget.removeCriteriaItemsInRange(index, index+1);
}
component.prototype.removeCriteriaItemsInRange = function(start, end)
{
    if(start >= 0 && end > 0 && end <= this.g_criteriaManager.rowCount)
    {
        var numItemsToDelete = end-start;
        var parent = this._gadget.firstContentChild.parent;
        for(var i=0; i<numItemsToDelete; i++)
        {
            parent.deleteChild(parent.getChildAt(start+1));
        }
        var indexToSelect = this.g_criteriaManager.selectedIndex; 
        if(indexToSelect >= start && indexToSelect < end)
        {
            --indexToSelect;
            if(indexToSelect < 0)
            {
                indexToSelect = 0;
            }
            this._gadget.setSelectedCriteriaIndex(indexToSelect);
        }
    }
}
component.prototype.getCriteriaItemAtIndex = function(index)
{
    var item = null;
    if(index >= 0 && index < this.g_criteriaManager.rowCount)
    {
        item = this.g_criteriaManager.getBoxAtRow(index);
    }
    return item;
}
component.prototype.getCriteriaItemsAsArray = function()
{
    var itemArray = shell.serviceManager.basics.array;
    var numItems = this.g_criteriaManager.rowCount;
    for(var i=0; i<numItems; i++)
    {
        itemArray.addValue(this.g_criteriaManager.getBoxAtRow(i));
    }
    return itemArray;
}
component.prototype.setSelectedCriteriaIndex = function(criteriaIndex)
{
    if(criteriaIndex >= 0 && criteriaIndex < this.g_criteriaManager.rowCount)
    {
        try
        {
            this.g_criteriaManager.getBoxAtRow(criteriaIndex).command();
        }
        catch (err)
        {
        }
    }
}
component.prototype.getSelectedCriteriaIndex = function(criteriaIndex)
{
    return this.g_criteriaManager.selectedIndex;
}
component.prototype.setSelectedCriteriaItem = function(item)
{
    if(item && item.parent.gadgetParent == this._gadget.getPartById("criteriaPopup"))
    {
        item.command();
    }
}
component.prototype.getSelectedCriteriaItem = function()
{
    return this.g_criteriaManager.selectedBox;
}
component.prototype.showCriteriaPopup = function()
{
    if(this._gadget.getAttribute("hideCriteriaMenu") != "true")
    {
        var curEvent = shell.currentEvent;
        if(curEvent)
        {
            curEvent.stopPropagation();
        }
        var popupBox = this._gadget.getPartById("criteriaPopup");
        this.g_inputField.blur();
        popupBox.collapsed = false;
        popupBox.hidden = false;
        popupBox.opened = true;
        this.alignCriteriaPopupWithGadget();
    }
}
component.prototype.getSearchCriteriaMenuItems = function()
{
    return this._gadget.getCriteriaItemsAsArray();
}
component.prototype.criteriaMenuItemSelected = function()
{
    var popupBox = this._gadget.getPartById("criteriaPopup");
    var event = shell.currentEvent;
    if (event)
    {
        var targetBox = event.targetBox;
        if (targetBox)
        {
            var selectedItem = targetBox;
            if(selectedItem.getAttribute("noFocusText"))
            {
                this.g_noFocusText = selectedItem.getAttribute("noFocusText");
            }
            else if(selectedItem.getAttribute("label"))
            {
                this.g_noFocusText = selectedItem.getAttribute("label");
            }
            else if(selectedItem.value)
            {
                this.g_noFocusText = selectedItem.value;
            }
            var iconSrc = selectedItem.getAttribute("icon");
            if(iconSrc && iconSrc.length > 0 && this._gadget.getAttribute("useIconsFromMenu"))
            {
                this._gadget.setAttribute("icon", iconSrc);
            }
            else
            {
                this._gadget.setAttribute("icon", this._gadget.getAttribute("defaultIconSrc"));
            }
            this._gadget.setAttribute("hintText", this.g_noFocusText);
            this.g_criteriaManager.selectedBox = selectedItem;
            if(this.criteriaHandlerFunc)
            {
                 this.criteriaHandlerFunc(this.criteriaHandlerContext, selectedItem);
            }
        }
    }
}
component.prototype.onCriteriaPopping = function()
{
    this._gadget.getPartById("searchCriteria").setAttribute("popped", "true");
    this.alignCriteriaPopupWithGadget();
    this.g_inputField.focus();
}
component.prototype.onCriteriaPopupClosed = function()
{
    this._gadget.getPartById("searchCriteria").setAttribute("popped", "false");
}
component.prototype.alignCriteriaPopupWithGadget = function()
{
    var menuPopup = this._gadget.getPartById("criteriaPopup");
    if (menuPopup)
    {
        menuPopup.anchor = this._gadget;
        menuPopup.left = this._gadget.left;
        menuPopup.top = this._gadget.boxHeight;
        var container = menuPopup.getPartById("container");
        if (container)
        {
            menuPopup.minWidth  = this._gadget.boxWidth + container.getStyle("marginRight").intValue;
        }
        else
        {
            menuPopup.minWidth = this._gadget.boxWidth;
        }
    }
}
component.prototype.showUnFocusedText = function()
{
    var unfocusedDisplay = this._gadget.getPartById("unfocusedTextDisplay");
    this.g_noFocusTextVisible  = true;
    unfocusedDisplay.collapsed = false;
}
component.prototype.removeUnFocusedText = function()
{
    var unfocusedDisplay = this._gadget.getPartById("unfocusedTextDisplay");
    this.g_noFocusTextVisible = false;
    unfocusedDisplay.collapsed=true;
}
component.prototype.inputBlurred = function()
{
    if(this.g_inputField.value == "")
    {
        this.showUnFocusedText();
    }
}
component.prototype.inputFocused = function()
{
    this.removeUnFocusedText();
}
component.prototype.inputAttributeSet = function()
{
    var curEvent = shell.currentEvent;
    if(curEvent.attributeName == "value")
    {
        var inputField = curEvent.targetBox;
        if(inputField.value == "")
        {
            this._gadget.setAttribute("hideClearButton", "true");
            if(!inputField.focused && !this._gadget.focused)
            {
                this.showUnFocusedText();
            }
        }
        else
        {
            this._gadget.setAttribute("hideClearButton", "false");
            this.removeUnFocusedText();
        }
    }
}
component.prototype.setValue = function(aVal)
{
    this.g_inputField.value = aVal;
}
component.prototype.showSearchPopup = function(bObeyDisplayRule)
{
    if(bObeyDisplayRule && this._gadget.getAttribute("hideHistoryPopup") == "true")
    {
        return;
    }
    var popupBox = this._gadget.getPartById("searchResultsPopup");
    if (popupBox)
    {
        popupBox.opened = true;
        this.alignSearchResultsPopupWithGadget();
    }
}
component.prototype.hideSearchPopup = function(bNoFocusChange)
{
    var popupBox = this._gadget.getPartById("searchResultsPopup");
    if (popupBox)
    {
        if(bNoFocusChange)
        {
            this.focusTextOnPopupClose = false;
        }
        popupBox.opened = false;
    }
}
component.prototype.onGoCommanded = function()
{
    var inputLabel = this._gadget.getAttribute("value");
    var selectedCategoryItem = this.g_criteriaManager.selectedBox;
    try
    {
        if(this.goButtonHandlerFunc)
        {
            if(this.goButtonHandlerContext)
            {
                this.goButtonHandlerFunc.call(this.goButtonHandlerContext, inputLabel, selectedCategoryItem);
            }
            else
            {
                this.goButtonHandlerFunc(inputLabel, selectedCategoryItem);
            }
        }
    }
    catch (err)
    {
    }
}
component.prototype.acquireDisplayResults = function(bIgnoreAutoSuggest)
{
    var numMatchesFound = 0;
    var popupBox = this._gadget.getPartById("searchResultsPopup");
    var inputLabel = this._gadget.getAttribute("value");
    var selectedCategoryItem = this.g_criteriaManager.selectedBox;
    popupBox.deleteContentChildren();
    var displayContents = null;
    if(bIgnoreAutoSuggest)
    {
        try
        {
            if(this.searchHistoryHandlerFunc)
            {
                if(this.searchHistoryHandlerContext)
                {
                    displayContents = this.searchHistoryHandlerFunc.call(this.searchHistoryHandlerContext, inputLabel, selectedCategoryItem);
                }
                else
                {
                    displayContents = this.searchHistoryHandlerFunc(inputLabel, selectedCategoryItem);
                }
            }
        }
        catch (err)
        {
        }
    }
    else
    {
        try
        {
            if(this.autoSuggestHandlerFunc)
            {
                if(this.autoSuggestHandlerContext)
                {
                    displayContents = this.autoSuggestHandlerFunc.call(this.autoSuggestHandlerContext, inputLabel, selectedCategoryItem);
                }
                else
                {
                    displayContents = this.autoSuggestHandlerFunc(inputLabel, selectedCategoryItem);
                }
            }
        }
        catch (err)
        {
        }
    }
    if(displayContents)
    {
        var numContents = displayContents.count;
        try
        {
            for(var i=0; i<numContents; i++)
            {
                popupBox.addContentChild(displayContents.valueAtIndex(i));
                numMatchesFound++;
            }
        }
        catch (err)
        {
        }
    }
    return numMatchesFound;
}
component.prototype.inputLabelChanged = function()
{
    var bUseAutoSuggest = this._gadget.getAttribute("useAutoSuggest");
    var inputLabel = this._gadget.getAttribute("value");
    if(bUseAutoSuggest == "true")
    {
        if(inputLabel && inputLabel != "")
        {
            var numMatches = this.acquireDisplayResults();
            if(numMatches > 0)
            {
                this.displayAutoSuggest = true;
                this.showSearchPopup();
            }
            else
            {
                this.hideSearchPopup(true);
            }
        }
        else
        {
            this.hideSearchPopup(true);
            this.displayMatchesOnly = false;
        }
    }
}
component.prototype.onSearchResultSelected = function()
{
    var event = shell.currentEvent;
    if (event)
    {
        var targetBox = event.targetBox;
        if (targetBox)
        {
            var selectedMenuItem = targetBox;
            if(selectedMenuItem)
            {
                var displayLabel = selectedMenuItem.getAttribute("label");
                if(!displayLabel)
                {
                    displayLabel = selectedMenuItem.getAttribute("value");
                }
                this._gadget.setAttribute("value", displayLabel);
                this.onGoCommanded();
            }
        }
    }
}
component.prototype.updateInputToSelection = function()
{
    var popupBox = this._gadget.getPartById("searchResultsPopup");
    var inputField = this._gadget.getPartById("inputField");
    if (popupBox && inputField)
    {
        var child = popupBox.firstChild;
        while (child)
        {
            if (child.getAttribute("current") == "true" && child.getAttribute("selectablePopupChild") == "true")
            {
                var label = child.getAttribute("label");
                if (label)
                {
                    this._gadget.setAttribute("value", label);
                }
                var value = child.getAttribute("value");
                if (value)
                {
                    this._gadget.setAttribute("value", value);
                }
                inputField.setCaretPos(-1);
                this.currentItemIndex = popupBox.getChildIndex(child);
                break;
            }
            child = child.nextSibling;
        }
    }
}
component.prototype.onSearchResultsPopping = function()
{
    var searchResultsPopup = this._gadget.getPartById("searchResults");
    if (searchResultsPopup)
    {
        searchResultsPopup.setAttribute("popped", "true");
    }
    if(!this.displayAutoSuggest)
    {
        this.acquireDisplayResults(true);
    }
    this.alignSearchResultsPopupWithGadget();
}
component.prototype.onSearchResultsPopupClosed = function()
{
    var searchResultsPopup = this._gadget.getPartById("searchResults");
    if (searchResultsPopup)
    {
        searchResultsPopup.setAttribute("popped", "false");
    }
    this._gadget.getPartById("inputField").setCaretPos(-1);
    this.displayAutoSuggest = false;
}
component.prototype.onSearchResultsPopped = function()
{
}
component.prototype.alignSearchResultsPopupWithGadget = function()
{
    var searchResultsPopup = this._gadget.getPartById("searchResultsPopup");
    if (searchResultsPopup)
    {
        searchResultsPopup.anchor = this._gadget;
        searchResultsPopup.top    = this._gadget.boxHeight;
        searchResultsPopup.left   = this._gadget.left;
        if (searchResultsPopup.boxWidth < this._gadget.boxWidth)
        {
            var container = searchResultsPopup.getPartById("container");
            if (container)
            {
                searchResultsPopup.minWidth  = this._gadget.boxWidth + container.getStyle("marginRight").intValue;
            }
            else
            {
                searchResultsPopup.minWidth  = this._gadget.boxWidth;
            }
        }
    }
}
component.prototype.transformFocusModeBinding = function()
{
    return (this._gadget.getAttribute("goButtonFocusable") == "true") ? "normal" : "ignore";
}
