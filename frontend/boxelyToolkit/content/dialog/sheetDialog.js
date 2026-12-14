/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/dialog/sheetDialog.js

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

 File Name:   sheetDialog.js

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

var ourWindow; 
var sceneParams = null;
var parentScene = null;
var parentIsEmbedded = false;
var boxToAlignSheet = null; 
var boundsTop =  9999999;
var boundsLeft = 9999999;
var boundsBottom = -1;
var boundsRight = -1;
var globalDockDifferenceY = 0; 
function initSheetDialog()
{
    ourWindow = scene.rootBox;
    sceneParams = scene.paramsDictionary;
    parentScene = scene.parentScene;
    try
    {
        parentScene = sceneParams.valueForKey("sceneBox");
        parentIsEmbedded = true;
    }
    catch (err)
    {
    }
    if(parentScene)
    {
        if(parentIsEmbedded)
        {
            boxToAlignSheet = parentScene;
        }
        else
        {
            boxToAlignSheet = parentScene.rootBox;
        }
        updateSceneDimensions();
        var sheetPane = scene.getBoxById("sheetPane");
        sheetPane.setAttribute("doSheetAnimation", "true");
        var sheetContentsPane = scene.getBoxById("sheetContentsPane");
        var fadeIn = scene.rootBox.getAttribute("fadeIn");
        if (!fadeIn || fadeIn == true)
            sheetContentsPane.setAttribute("doSheetContentsAnimation", "true");
        else
            sheetContentsPane.setStyle("opacity", "100");
    }
}
function updateSceneDimensions()
{
    globalDockDifferenceY = (ourWindow.screenY-ourWindow.top);
    addToWindowBounds(boxToAlignSheet.screenY, boxToAlignSheet.screenX, boxToAlignSheet.boxHeight, boxToAlignSheet.boxWidth);
    var sheetPane = scene.getBoxById("sheetPane");
    var customContentWidth = 0;
    var customContentHeight = 0;
    var customSheetContainer = scene.getBoxById("customSheetContainer");
    if (customSheetContainer && customSheetContainer.collapsed == false)
    {
        var customContentBox = customSheetContainer.firstChild;
        var paddingLeft = parseInt(customSheetContainer.getStyle("paddingLeft").stringValue);
        var paddingRight = parseInt(customSheetContainer.getStyle("paddingRight").stringValue);
        var paddingTop = parseInt(customSheetContainer.getStyle("paddingTop").stringValue);
        var paddingBottom = parseInt(customSheetContainer.getStyle("paddingBottom").stringValue);
        if (customSheetContainer && customContentBox)
        {
            customContentWidth = customContentBox.boxWidth+paddingLeft+paddingRight;
            customContentHeight = customContentBox.boxHeight+paddingTop+paddingBottom;
        }
    }
    var contentHeight = sheetPane.firstChild.boxHeight;
    if (contentHeight < customContentHeight)
    {
        contentHeight = customContentHeight;
    }
    sheetPane.setAttribute("expandHeight", contentHeight);
    var innerWidth = sheetPane.firstChild.boxWidth;
    if (innerWidth < customContentWidth)
    {
        innerWidth = customContentWidth;
    }
    if(innerWidth > sheetPane.minWidth)
    {
        sheetPane.minWidth = innerWidth;
    }
    sheetPane.width = sheetPane.minWidth;
    scene.layout();
    var shadowPadding = parseInt(sheetPane.getStyleString("shadowRadius")) * 4;
    var heightToTest = (contentHeight > sheetPane.minHeight) ? contentHeight : sheetPane.minHeight;
    var totalSheetHeight = heightToTest + shadowPadding + sheetPane.getStyle("marginTop").intValue;
    var totalSheetWidth = sheetPane.minWidth + shadowPadding;
    var sheetScreenTop = boxToAlignSheet.screenY;
    var centerX = boxToAlignSheet.screenX + (boxToAlignSheet.boxWidth / 2);
    var sheetScreenLeft = centerX - (sheetPane.boxWidth / 2);
    addToWindowBounds(sheetScreenTop-shadowPadding,
                      sheetScreenLeft-shadowPadding,
                      totalSheetHeight + shadowPadding,
                      totalSheetWidth + shadowPadding);
    fitToWindowBounds();
    sheetPane.top = (sheetScreenTop-globalDockDifferenceY) - ourWindow.top;
    sheetPane.left = sheetScreenLeft - ourWindow.left;
}
function addToWindowBounds(screenY, screenX, height, width)
{
    if(boundsTop > screenY)
    {
        boundsTop = screenY;
    }
    if(boundsLeft > screenX)
    {
        boundsLeft = screenX;
    }
    if(boundsBottom < (screenY + height))
    {
        boundsBottom = screenY + height;
    }
    if(boundsRight < (screenX + width))
    {
        boundsRight = screenX + width;
    }
}
function fitToWindowBounds()
{
    scene.rootBox.top = boundsTop - globalDockDifferenceY;
    scene.rootBox.left = boundsLeft;
    scene.rootBox.minWidth = boundsRight - boundsLeft;
    scene.rootBox.minHeight = boundsBottom - boundsTop;
}
function onSheetClose()
{
    if(!closeTimer)
    {
        var event = shell.currentEvent;
        if (event)
            event.stopPropagation();
        performDelayedClose();
    }
}
var closeTimer = null;
function performDelayedClose()
{
    onClose();
    var sheetPane = scene.getBoxById("sheetPane");
    sheetPane.removeAttribute("doSheetAnimation", false);
    var sheetContentsPane = scene.getBoxById("sheetContentsPane");
    sheetContentsPane.removeAttribute("doSheetContentsAnimation", false);
    closeTimer = shell.serviceManager.basics.timer;
    closeTimer.setForOffset(scene, "close", 125);
}
function onDestroyed()
{
    closeTimer = null;
}
var m_oResults;
var m_sDialogType;
var k_dialogTypeOK = "alert";
var k_dialogTypeConfirm = "confirm";
var k_dialogTypePrompt = "prompt";
var k_dialogTypeCheckboxConfirm = "checkboxConfirm";
function applyDialogParameters()
{
    var sTitle, sText, sSubText;
    var sConfirmButton, sCancelButton, sAlternateButton;
    var sConfirmTooltip, sCancelTooltip, sAlternateTooltip;    
    var sAlternateButtonIndex = "2";
    var sChecked, sCheckText;
    var sInputText, sMessageIcon, sErrorCode;
    var sSize, sWidth, sHeight, sMessageIconWidth, sMessageIconHeight;
    var sCustomContent;
    var params = scene.paramsDictionary;
    if(params)
    {
        var keys = params.allKeys();
        for(var i=0;i<keys.count;i++)
        {
            var key = keys.getValue(i);
            switch(key)
            {
                case "titleText":
                    sTitle = params.valueForKey(key);
                    break;
                case "bodyText":
                    sText = params.valueForKey(key);
                    break;
                case "subText":
                    sSubText = params.valueForKey(key);
                    break;
                case "dialogType":
                    m_sDialogType = params.valueForKey(key);
                    break;
                case "confirmButton":
                    sConfirmButton = params.valueForKey(key);
                    break;
                case "confirmTooltip":
                    sConfirmTooltip = params.valueForKey(key);
                    break;                    
                case "cancelButton":
                    sCancelButton = params.valueForKey(key);
                    break;
                case "cancelTooltip":
                    sCancelTooltip = params.valueForKey(key);
                    break;            
                case "alternateButton":
                    sAlternateButton = params.valueForKey(key);
                    break;
                case "alternateTooltip":
                    sAlternateTooltip = params.valueForKey(key);
                    break;           
                case "alternateButtonIndex":
                    sAlternateButtonIndex = params.valueForKey(key);
                    break;
                case "results":
                    m_oResults = params.valueForKey(key);
                    break;
                case "checked":
                    sChecked = params.valueForKey(key);
                    break;
                case "checkText":
                    sCheckText = params.valueForKey(key);
                    break;
                case "inputText":
                    sInputText = params.valueForKey(key);
                    break;
                case "messageIcon":
                    sMessageIcon = params.valueForKey(key);
                    break;
                case "errorCode":
                    sErrorCode = params.valueForKey(key);
                    break;
                case "width":
                    sWidth = params.valueForKey(key);
                    break;
                case "height":
                    sHeight = params.valueForKey(key);
                    break;
                case "messageIconWidth":
                    sMessageIconWidth = params.valueForKey(key);
                    break;
                case "messageIconHeight":
                    sMessageIconHeight = params.valueForKey(key);
                    break;
                case "customContent":
                    sCustomContent = params.valueForKey(key);
                    break;
            }
        }
        params = null;
    }
    if(!m_sDialogType) m_sDialogType = k_dialogTypeOK;
    if(m_oResults) m_oResults.results = false;
    var accDescription = "";
    if(sCustomContent)
    {
        var sheetBodyContainer = scene.getBoxById("sheetBodyContainer");
        sheetBodyContainer.collapsed= true;
        var customSheetContainer = scene.getBoxById("customSheetContainer");
        customSheetContainer.addChild(sCustomContent);
        customSheetContainer.collapsed = false;
    }
    else
    {
        if(sText)
        {
            accDescription = sText;
            scene.rootBox.setAttribute("accDescription", sText);
            scene.getBoxById("textArea").collapsed = false;
            scene.getBoxById("textArea").value = sText;
        }
        if(sSubText)
        {
            accDescription += ", " + sSubText;
            scene.getBoxById("subTextArea").collapsed = false;
            scene.getBoxById("subTextArea").value = sSubText;
        }
        scene.rootBox.setAttribute("accDescription", accDescription);
        if(sConfirmButton)
            scene.getBoxById("btnYes").setAttribute("label", sConfirmButton);            
        if (sConfirmTooltip)
            scene.getBoxById("btnYes").setAttribute("tooltip", sConfirmTooltip);        
        else if(sConfirmButton)
            scene.getBoxById("btnYes").setAttribute("tooltip", sConfirmButton);
        if(sCancelButton)
            scene.getBoxById("btnNo").setAttribute("label", sCancelButton);
        if (sCancelTooltip)
            scene.getBoxById("btnNo").setAttribute("tooltip", sCancelTooltip);
        else if(sCancelButton)
            scene.getBoxById("btnNo").setAttribute("tooltip", sCancelButton);
        if(sAlternateButton)
            scene.getBoxById("btnAlt").setAttribute("label", sAlternateButton);
        if (sAlternateTooltip)
            scene.getBoxById("btnAlt").setAttribute("tooltip", sAlternateTooltip);        
        else if(sAlternateButton)
            scene.getBoxById("btnAlt").setAttribute("tooltip", sAlternateButton);
        if(sAlternateButtonIndex != "2")
            scene.getBoxById("buttonGroup").insertChildAt(scene.getBoxById("btnAlt"),sAlternateButtonIndex);
        if(sMessageIcon)
        {
            var oIconBox = scene.getBoxById("messageIcon");
            oIconBox.src = sMessageIcon;
            oIconBox.collapsed = false;
            if (sMessageIconWidth)
                oIconBox.width = sMessageIconWidth;
            if (sMessageIconHeight)
                oIconBox.height = sMessageIconHeight;
            if(!sText)
            {
                oIconBox.setStyle("margin", "0");
                oIconBox.parent.setStyle("hAlign", "center");
                scene.getBoxById("textArea").collapsed = true;
            }
            oIconBox = null;
        }
        if(sErrorCode)
        {
            scene.getBoxById("errorCode").value = sErrorCode;
        }
    }
    if(sTitle)
    {
        scene.rootBox.setAttribute("title", sTitle);
        scene.getBoxById("titleText").value = sTitle;
    }
    if(m_sDialogType == k_dialogTypeOK)
    {
        scene.getBoxById("btnNo").collapsed = true;
    }
    else if(m_sDialogType == k_dialogTypePrompt)
    {
        if(!sInputText)
            sInputText = '';
        scene.getBoxById("promptInput").value = sInputText;
        scene.getBoxById("promptInput").collapsed = false;
    }
    else if(m_sDialogType == k_dialogTypeCheckboxConfirm)
    {
        scene.getBoxById("dialogBody").setStyle("minHeight", "40");
        scene.getBoxById("checkBox").collapsed = false;
        if(sChecked && sChecked == "true")
            scene.getBoxById("checkBox").setAttribute("toggled", "true");
        if(sCheckText)
            scene.getBoxById("checkBox").setAttribute("label", sCheckText);
    }
    scene.layout();
}
function onPresented()
{
    if(m_sDialogType == k_dialogTypePrompt)
        scene.getBoxById("promptInput").focus();
    else
        scene.getBoxById("btnYes").focus();
}
function onYes()
{
    if(m_oResults)
    {
        m_oResults.results = true;
        m_oResults.buttonLabel = scene.getBoxById("btnYes").label;
    }
    scene.close();
}
function onNo()
{
    if(m_oResults)
    {
        m_oResults.results = false;
        m_oResults.buttonLabel = scene.getBoxById("btnNo").label;
    }
    scene.close();
}
function onAlternative()
{
    if(m_oResults)
    {
        m_oResults.results = false;
        m_oResults.buttonLabel = scene.getBoxById("btnAlt").label;
    }
    scene.close();
}
function onClose()
{
    if(m_oResults)
    {
        if(scene.getBoxById("checkBox").getAttribute("toggled") == "true")
            m_oResults.checked = true;
        else
            m_oResults.checked = false;
        m_oResults.inputText = scene.getBoxById("promptInput").value;
    }
}