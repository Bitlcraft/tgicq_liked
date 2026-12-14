/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/core/tooltipPopup.js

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

 File Name:   tooltipPopup.js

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
}
component.prototype.onBoxCreated = function()
{
    var container = this._gadget.getPartById("container");
    var toolText = this._gadget.getPartById("toolText");
    if (container && toolText)
    {
        var containerMarginLeft = container.getStyle("marginLeft").intValue;
        var containerMarginRight = container.getStyle("marginRight").intValue;
        var containerPaddingLeft = container.getStyle("paddingLeft").intValue;
        var containerPaddingRight = container.getStyle("paddingRight").intValue;
        var textMarginLeft = toolText.getStyle("marginLeft").intValue;
        var textMarginRight = toolText.getStyle("marginRight").intValue;
        var textPaddingLeft = toolText.getStyle("paddingLeft").intValue;
        var textPaddingRight = toolText.getStyle("paddingRight").intValue;
        var maxWidth = appUtils.workAreaWidth - containerMarginLeft - containerMarginRight
            - containerPaddingLeft - containerPaddingRight - textMarginLeft - textMarginRight
            - textPaddingLeft - textPaddingRight - 1;
        toolText.setStyle("maxWidth", maxWidth);
    }
}
